using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TaskOps.Application.Modules.Issues;
using TaskOps.Application.Modules.Notifications;
using TaskOps.Application.SharedKernel.Events;
using TaskOps.Domain.Modules.Notifications;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Infrastructure.Modules.Notifications;

internal sealed class IssueNotificationHandler(
    TaskOpsDbContext dbContext,
    TimeProvider timeProvider) :
    IApplicationEventHandler<IssueAssignedEvent>,
    IApplicationEventHandler<IssueStatusChangedEvent>,
    IApplicationEventHandler<IssueCommentAddedEvent>
{
    private static readonly Regex MentionRegex = new(
        @"(?<!\S)@(?<email>[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,})",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public async Task HandleAsync(IssueAssignedEvent applicationEvent, CancellationToken cancellationToken)
    {
        await AddNotificationAsync(
            applicationEvent.AssigneeUserId,
            applicationEvent.ActorUserId,
            applicationEvent.OrganizationId,
            applicationEvent.ProjectId,
            applicationEvent.IssueId,
            NotificationType.IssueAssigned,
            applicationEvent.SourceId,
            $"Assigned to {applicationEvent.IssueKey}",
            $"{applicationEvent.ActorDisplayName} assigned you to {applicationEvent.IssueKey}: {applicationEvent.IssueTitle}.",
            cancellationToken);
    }

    public async Task HandleAsync(IssueStatusChangedEvent applicationEvent, CancellationToken cancellationToken)
    {
        if (applicationEvent.AssigneeUserId is not { } assigneeUserId)
        {
            return;
        }

        await AddNotificationAsync(
            assigneeUserId,
            applicationEvent.ActorUserId,
            applicationEvent.OrganizationId,
            applicationEvent.ProjectId,
            applicationEvent.IssueId,
            NotificationType.IssueStatusChanged,
            applicationEvent.SourceId,
            $"{applicationEvent.IssueKey} moved to {applicationEvent.NewStatus}",
            $"{applicationEvent.ActorDisplayName} changed {applicationEvent.IssueKey} from {applicationEvent.OldStatus} to {applicationEvent.NewStatus}.",
            cancellationToken);
    }

    public async Task HandleAsync(IssueCommentAddedEvent applicationEvent, CancellationToken cancellationToken)
    {
        var mentionedUserIds = await GetMentionedUserIdsAsync(
            applicationEvent.OrganizationId,
            applicationEvent.Body,
            cancellationToken);

        foreach (var mentionedUserId in mentionedUserIds)
        {
            await AddNotificationAsync(
                mentionedUserId,
                applicationEvent.AuthorUserId,
                applicationEvent.OrganizationId,
                applicationEvent.ProjectId,
                applicationEvent.IssueId,
                NotificationType.IssueCommentMention,
                applicationEvent.CommentId,
                $"Mentioned in {applicationEvent.IssueKey}",
                $"{applicationEvent.AuthorDisplayName} mentioned you in a comment on {applicationEvent.IssueKey}.",
                cancellationToken);
        }

        var watcherUserIds = await dbContext.IssueWatches
            .AsNoTracking()
            .Where(watch =>
                watch.OrganizationId == applicationEvent.OrganizationId &&
                watch.IssueId == applicationEvent.IssueId)
            .Select(watch => watch.Watcher.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var watcherUserId in watcherUserIds.Except(mentionedUserIds))
        {
            await AddNotificationAsync(
                watcherUserId,
                applicationEvent.AuthorUserId,
                applicationEvent.OrganizationId,
                applicationEvent.ProjectId,
                applicationEvent.IssueId,
                NotificationType.WatchedIssueComment,
                applicationEvent.CommentId,
                $"New comment on {applicationEvent.IssueKey}",
                $"{applicationEvent.AuthorDisplayName} commented on {applicationEvent.IssueKey}: {applicationEvent.IssueTitle}.",
                cancellationToken);
        }
    }

    private async Task<IReadOnlyCollection<Guid>> GetMentionedUserIdsAsync(
        Guid organizationId,
        string body,
        CancellationToken cancellationToken)
    {
        var normalizedEmails = MentionRegex
            .Matches(body)
            .Select(match => match.Groups["email"].Value.ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (normalizedEmails.Length == 0)
        {
            return [];
        }

        return await dbContext.OrganizationMembers
            .AsNoTracking()
            .Where(member => member.OrganizationId == organizationId)
            .Where(member => normalizedEmails.Contains(member.User.NormalizedEmail))
            .Select(member => member.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    private async Task AddNotificationAsync(
        Guid recipientUserId,
        Guid actorUserId,
        Guid organizationId,
        Guid? projectId,
        Guid? issueId,
        NotificationType type,
        Guid sourceId,
        string title,
        string body,
        CancellationToken cancellationToken)
    {
        if (recipientUserId == actorUserId ||
            HasPendingNotification(recipientUserId, type, sourceId) ||
            await HasPersistedNotificationAsync(recipientUserId, type, sourceId, cancellationToken))
        {
            return;
        }

        dbContext.Notifications.Add(new Notification
        {
            Id = Guid.NewGuid(),
            RecipientUserId = recipientUserId,
            OrganizationId = organizationId,
            ProjectId = projectId,
            IssueId = issueId,
            Type = type,
            SourceId = sourceId,
            Title = title,
            Body = body,
            CreatedAt = timeProvider.GetUtcNow()
        });
    }

    private bool HasPendingNotification(Guid recipientUserId, NotificationType type, Guid sourceId) =>
        dbContext.ChangeTracker
            .Entries<Notification>()
            .Any(entry =>
                entry.State == EntityState.Added &&
                entry.Entity.RecipientUserId == recipientUserId &&
                entry.Entity.Type == type &&
                entry.Entity.SourceId == sourceId);

    private async Task<bool> HasPersistedNotificationAsync(
        Guid recipientUserId,
        NotificationType type,
        Guid sourceId,
        CancellationToken cancellationToken) =>
        await dbContext.Notifications.AnyAsync(
            notification =>
                notification.RecipientUserId == recipientUserId &&
                notification.Type == type &&
                notification.SourceId == sourceId,
            cancellationToken);
}
