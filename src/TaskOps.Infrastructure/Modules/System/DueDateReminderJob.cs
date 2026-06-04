using Microsoft.EntityFrameworkCore;
using TaskOps.Application.Modules.System;
using TaskOps.Domain.Modules.Notifications;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Infrastructure.Modules.System;

internal sealed class DueDateReminderJob(
    TaskOpsDbContext dbContext,
    TimeProvider timeProvider) : IDueDateReminderJob
{
    public async Task RunAsync()
    {
        var reminderDate = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime).AddDays(1);
        var issues = await dbContext.Issues
            .AsNoTracking()
            .Where(issue => issue.DueDate == reminderDate && issue.AssigneeId != null)
            .Select(issue => new DueIssue(
                issue.OrganizationId,
                issue.ProjectId,
                issue.Id,
                issue.Project.Key + "-" + issue.Number,
                issue.Title,
                issue.Assignee!.UserId))
            .ToListAsync();

        var now = timeProvider.GetUtcNow();

        foreach (var issue in issues)
        {
            if (await NotificationExistsAsync(issue.AssigneeUserId, issue.IssueId))
            {
                continue;
            }

            dbContext.Notifications.Add(new Notification
            {
                Id = Guid.NewGuid(),
                RecipientUserId = issue.AssigneeUserId,
                OrganizationId = issue.OrganizationId,
                ProjectId = issue.ProjectId,
                IssueId = issue.IssueId,
                Type = NotificationType.IssueDueDateReminder,
                SourceId = issue.IssueId,
                Title = $"{issue.IssueKey} is due tomorrow",
                Body = $"{issue.IssueKey}: {issue.IssueTitle} is due on {reminderDate:yyyy-MM-dd}.",
                CreatedAt = now
            });
        }

        await dbContext.SaveChangesAsync();
    }

    private async Task<bool> NotificationExistsAsync(Guid recipientUserId, Guid issueId) =>
        await dbContext.Notifications.AnyAsync(notification =>
            notification.RecipientUserId == recipientUserId &&
            notification.Type == NotificationType.IssueDueDateReminder &&
            notification.SourceId == issueId);

    private sealed record DueIssue(
        Guid OrganizationId,
        Guid ProjectId,
        Guid IssueId,
        string IssueKey,
        string IssueTitle,
        Guid AssigneeUserId);
}
