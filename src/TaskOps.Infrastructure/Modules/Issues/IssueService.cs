using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TaskOps.Application.Modules.Issues;
using TaskOps.Application.Modules.Organizations.Access;
using TaskOps.Application.SharedKernel.Api;
using TaskOps.Application.SharedKernel.Events;
using TaskOps.Domain.Modules.Issues;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Infrastructure.Modules.Issues;

internal sealed class IssueService(
    TaskOpsDbContext dbContext,
    IOrganizationContext organizationContext,
    IssueCommentService issueComments,
    IssueActivityWriter activityWriter,
    IApplicationEventPublisher eventPublisher,
    TimeProvider timeProvider) : IIssueService
{
    private static readonly object Empty = new();

    public async Task<ServiceResult<PagedResponse<IssueListItemResponse>, IssueFailure>> ListIssuesAsync(
        Guid organizationId,
        IssueListQuery query,
        CancellationToken cancellationToken)
    {
        var response = await IssueQueries.ListAsync(dbContext, organizationId, query, cancellationToken);
        return Success(response);
    }

    public async Task<ServiceResult<IssueResponse, IssueFailure>> CreateIssueAsync(
        Guid organizationId,
        CreateIssueRequest request,
        CancellationToken cancellationToken)
    {
        _ = IssueValidation.TryParseNamedEnum<IssuePriority>(request.Priority, out var priority);
        Guid issueId;
        await using (var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            var projectId = await IssueNumbering.TryLockActiveProjectAsync(
                dbContext,
                organizationId,
                request.ProjectId,
                cancellationToken);
            if (projectId is null)
            {
                return Failure<IssueResponse>(IssueFailure.ProjectNotFound);
            }

            MemberNotificationSnapshot? assignee = null;
            if (request.AssigneeId is { } assigneeId)
            {
                assignee = await GetMemberSnapshotAsync(organizationId, assigneeId, cancellationToken);
                if (assignee is null)
                {
                    return Failure<IssueResponse>(IssueFailure.AssigneeNotOrganizationMember);
                }
            }

            var nextNumber = await IssueNumbering.GetNextNumberAsync(
                dbContext,
                organizationId,
                projectId.Value,
                cancellationToken);
            var projectKey = await GetProjectKeyAsync(organizationId, projectId.Value, cancellationToken);
            var issue = new Issue
            {
                Id = Guid.NewGuid(),
                OrganizationId = organizationId,
                ProjectId = projectId.Value,
                Number = nextNumber,
                Title = request.Title!.Trim(),
                Description = IssueValidation.NormalizeOptional(request.Description),
                Status = IssueStatus.Todo,
                Priority = priority,
                AssigneeId = request.AssigneeId,
                DueDate = request.DueDate
            };

            issueId = issue.Id;
            dbContext.Issues.Add(issue);
            activityWriter.Add(
                organizationId,
                issueId,
                IssueActivityType.IssueCreated);

            if (assignee is not null)
            {
                var actor = await GetActorSnapshotAsync(organizationId, cancellationToken);
                await eventPublisher.PublishAsync(
                    new IssueAssignedEvent(
                        organizationId,
                        projectId.Value,
                        issueId,
                        issueId,
                        FormatIssueKey(projectKey, nextNumber),
                        issue.Title,
                        actor.UserId,
                        actor.DisplayName,
                        assignee.UserId),
                    cancellationToken);
            }

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (PostgresErrors.IsUniqueViolation(exception, "IX_Issues_OrganizationId_ProjectId_Number"))
            {
                return Failure<IssueResponse>(IssueFailure.IssueNumberConflict);
            }
        }

        return await LoadIssueResponseAsync(organizationId, issueId, cancellationToken);
    }

    public async Task<ServiceResult<IssueResponse, IssueFailure>> GetIssueAsync(
        Guid organizationId,
        Guid issueId,
        CancellationToken cancellationToken) =>
        await LoadIssueResponseAsync(organizationId, issueId, cancellationToken);

    public async Task<ServiceResult<IssueResponse, IssueFailure>> UpdateIssueAsync(
        Guid organizationId,
        Guid issueId,
        UpdateIssueRequest request,
        CancellationToken cancellationToken)
    {
        var issue = await dbContext.Issues.FirstOrDefaultAsync(
            issue => issue.OrganizationId == organizationId && issue.Id == issueId,
            cancellationToken);
        if (issue is null)
        {
            return Failure<IssueResponse>(IssueFailure.NotFound);
        }

        var title = request.Title!.Trim();
        var description = IssueValidation.NormalizeOptional(request.Description);
        var changed = issue.Title != title || issue.Description != description;

        issue.Title = title;
        issue.Description = description;

        if (changed)
        {
            activityWriter.Add(
                organizationId,
                issueId,
                IssueActivityType.DetailsUpdated,
                "details");
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return await LoadIssueResponseAsync(organizationId, issueId, cancellationToken);
    }

    public async Task<ServiceResult<IssueResponse, IssueFailure>> AssignIssueAsync(
        Guid organizationId,
        Guid issueId,
        AssignIssueRequest request,
        CancellationToken cancellationToken)
    {
        var issue = await dbContext.Issues.FirstOrDefaultAsync(
            issue => issue.OrganizationId == organizationId && issue.Id == issueId,
            cancellationToken);
        if (issue is null)
        {
            return Failure<IssueResponse>(IssueFailure.NotFound);
        }

        MemberNotificationSnapshot? newAssignee = null;
        if (request.AssigneeId is { } assigneeId)
        {
            newAssignee = await GetMemberSnapshotAsync(organizationId, assigneeId, cancellationToken);
            if (newAssignee is null)
            {
                return Failure<IssueResponse>(IssueFailure.AssigneeNotOrganizationMember);
            }
        }

        var changed = issue.AssigneeId != request.AssigneeId;
        var oldAssignee = changed
            ? await GetMemberSnapshotAsync(organizationId, issue.AssigneeId, cancellationToken)
            : null;
        var issueSnapshot = changed
            ? await GetIssueNotificationSnapshotAsync(organizationId, issueId, cancellationToken)
            : null;

        issue.AssigneeId = request.AssigneeId;

        if (changed)
        {
            var activity = activityWriter.Add(
                organizationId,
                issueId,
                IssueActivityType.AssigneeChanged,
                "assignee",
                oldAssignee?.DisplayName,
                newAssignee?.DisplayName);

            if (newAssignee is not null && issueSnapshot is not null)
            {
                var actor = await GetActorSnapshotAsync(organizationId, cancellationToken);
                await eventPublisher.PublishAsync(
                    new IssueAssignedEvent(
                        organizationId,
                        issueSnapshot.ProjectId,
                        issueId,
                        activity.Id,
                        issueSnapshot.IssueKey,
                        issueSnapshot.IssueTitle,
                        actor.UserId,
                        actor.DisplayName,
                        newAssignee.UserId),
                    cancellationToken);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return await LoadIssueResponseAsync(organizationId, issueId, cancellationToken);
    }

    public async Task<ServiceResult<IssueResponse, IssueFailure>> ChangeStatusAsync(
        Guid organizationId,
        Guid issueId,
        ChangeIssueStatusRequest request,
        CancellationToken cancellationToken)
    {
        _ = IssueValidation.TryParseNamedEnum<IssueStatus>(request.Status, out var status);
        var issue = await dbContext.Issues.FirstOrDefaultAsync(
            issue => issue.OrganizationId == organizationId && issue.Id == issueId,
            cancellationToken);
        if (issue is null)
        {
            return Failure<IssueResponse>(IssueFailure.NotFound);
        }

        var membership = organizationContext.Membership;
        if (!IssueAccessPolicy.CanManageIssues(membership.Role) &&
            !IssueAccessPolicy.CanAssignedDeveloperChangeStatus(membership, issue.AssigneeId))
        {
            return Failure<IssueResponse>(IssueFailure.Forbidden);
        }

        var oldStatus = issue.Status;
        var issueSnapshot = oldStatus != status
            ? await GetIssueNotificationSnapshotAsync(organizationId, issueId, cancellationToken)
            : null;
        issue.Status = status;

        if (oldStatus != status)
        {
            var activity = activityWriter.Add(
                organizationId,
                issueId,
                IssueActivityType.StatusChanged,
                "status",
                oldStatus.ToString(),
                status.ToString());

            if (issueSnapshot is not null)
            {
                var actor = await GetActorSnapshotAsync(organizationId, cancellationToken);
                await eventPublisher.PublishAsync(
                    new IssueStatusChangedEvent(
                        organizationId,
                        issueSnapshot.ProjectId,
                        issueId,
                        activity.Id,
                        issueSnapshot.IssueKey,
                        issueSnapshot.IssueTitle,
                        actor.UserId,
                        actor.DisplayName,
                        issueSnapshot.AssigneeUserId,
                        oldStatus.ToString(),
                        status.ToString()),
                    cancellationToken);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return await LoadIssueResponseAsync(organizationId, issueId, cancellationToken);
    }

    public async Task<ServiceResult<IssueResponse, IssueFailure>> ChangePriorityAsync(
        Guid organizationId,
        Guid issueId,
        ChangeIssuePriorityRequest request,
        CancellationToken cancellationToken)
    {
        _ = IssueValidation.TryParseNamedEnum<IssuePriority>(request.Priority, out var priority);
        var issue = await dbContext.Issues.FirstOrDefaultAsync(
            issue => issue.OrganizationId == organizationId && issue.Id == issueId,
            cancellationToken);
        if (issue is null)
        {
            return Failure<IssueResponse>(IssueFailure.NotFound);
        }

        var oldPriority = issue.Priority;
        issue.Priority = priority;

        if (oldPriority != priority)
        {
            activityWriter.Add(
                organizationId,
                issueId,
                IssueActivityType.PriorityChanged,
                "priority",
                oldPriority.ToString(),
                priority.ToString());
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return await LoadIssueResponseAsync(organizationId, issueId, cancellationToken);
    }

    public async Task<ServiceResult<IssueResponse, IssueFailure>> SetDueDateAsync(
        Guid organizationId,
        Guid issueId,
        SetIssueDueDateRequest request,
        CancellationToken cancellationToken)
    {
        var issue = await dbContext.Issues.FirstOrDefaultAsync(
            issue => issue.OrganizationId == organizationId && issue.Id == issueId,
            cancellationToken);
        if (issue is null)
        {
            return Failure<IssueResponse>(IssueFailure.NotFound);
        }

        var oldDueDate = issue.DueDate;
        issue.DueDate = request.DueDate;

        if (oldDueDate != request.DueDate)
        {
            activityWriter.Add(
                organizationId,
                issueId,
                IssueActivityType.DueDateChanged,
                "dueDate",
                FormatDate(oldDueDate),
                FormatDate(request.DueDate));
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return await LoadIssueResponseAsync(organizationId, issueId, cancellationToken);
    }

    public async Task<ServiceResult<PagedResponse<IssueCommentResponse>, IssueFailure>> ListIssueCommentsAsync(
        Guid organizationId,
        Guid issueId,
        PageRequest page,
        CancellationToken cancellationToken) =>
        await issueComments.ListAsync(organizationId, issueId, page, cancellationToken);

    public async Task<ServiceResult<IssueCommentResponse, IssueFailure>> CreateIssueCommentAsync(
        Guid organizationId,
        Guid issueId,
        CreateIssueCommentRequest request,
        CancellationToken cancellationToken) =>
        await issueComments.CreateAsync(organizationId, issueId, request, cancellationToken);

    public async Task<ServiceResult<IssueCommentResponse, IssueFailure>> UpdateIssueCommentAsync(
        Guid organizationId,
        Guid issueId,
        Guid commentId,
        UpdateIssueCommentRequest request,
        CancellationToken cancellationToken) =>
        await issueComments.UpdateAsync(organizationId, issueId, commentId, request, cancellationToken);

    public async Task<ServiceResult<object, IssueFailure>> DeleteIssueCommentAsync(
        Guid organizationId,
        Guid issueId,
        Guid commentId,
        CancellationToken cancellationToken) =>
        await issueComments.DeleteAsync(organizationId, issueId, commentId, cancellationToken);

    public async Task<ServiceResult<object, IssueFailure>> WatchIssueAsync(
        Guid organizationId,
        Guid issueId,
        CancellationToken cancellationToken)
    {
        if (!await IssueExistsAsync(organizationId, issueId, cancellationToken))
        {
            return Failure<object>(IssueFailure.NotFound);
        }

        var watcherMemberId = organizationContext.Membership.Id;
        var exists = await dbContext.IssueWatches.AnyAsync(
            watch =>
                watch.OrganizationId == organizationId &&
                watch.IssueId == issueId &&
                watch.WatcherMemberId == watcherMemberId,
            cancellationToken);
        if (!exists)
        {
            dbContext.IssueWatches.Add(new IssueWatch
            {
                Id = Guid.NewGuid(),
                OrganizationId = organizationId,
                IssueId = issueId,
                WatcherMemberId = watcherMemberId,
                CreatedAt = timeProvider.GetUtcNow()
            });

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return Success(Empty);
    }

    public async Task<ServiceResult<object, IssueFailure>> UnwatchIssueAsync(
        Guid organizationId,
        Guid issueId,
        CancellationToken cancellationToken)
    {
        if (!await IssueExistsAsync(organizationId, issueId, cancellationToken))
        {
            return Failure<object>(IssueFailure.NotFound);
        }

        await dbContext.IssueWatches
            .Where(watch =>
                watch.OrganizationId == organizationId &&
                watch.IssueId == issueId &&
                watch.WatcherMemberId == organizationContext.Membership.Id)
            .ExecuteDeleteAsync(cancellationToken);

        return Success(Empty);
    }

    public async Task<ServiceResult<PagedResponse<IssueActivityResponse>, IssueFailure>> ListIssueActivityAsync(
        Guid organizationId,
        Guid issueId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var response = await IssueQueries.ListActivityAsync(dbContext, organizationId, issueId, page, cancellationToken);

        return response is null
            ? Failure<PagedResponse<IssueActivityResponse>>(IssueFailure.NotFound)
            : Success(response);
    }

    private async Task<ServiceResult<IssueResponse, IssueFailure>> LoadIssueResponseAsync(
        Guid organizationId,
        Guid issueId,
        CancellationToken cancellationToken)
    {
        var response = await IssueQueries.GetAsync(dbContext, organizationId, issueId, cancellationToken);

        return response is null
            ? Failure<IssueResponse>(IssueFailure.NotFound)
            : Success(response);
    }

    private async Task<bool> IssueExistsAsync(
        Guid organizationId,
        Guid issueId,
        CancellationToken cancellationToken) =>
        await dbContext.Issues
            .AsNoTracking()
            .AnyAsync(issue => issue.OrganizationId == organizationId && issue.Id == issueId, cancellationToken);

    private async Task<string> GetProjectKeyAsync(
        Guid organizationId,
        Guid projectId,
        CancellationToken cancellationToken) =>
        await dbContext.Projects
            .AsNoTracking()
            .Where(project => project.OrganizationId == organizationId && project.Id == projectId)
            .Select(project => project.Key)
            .FirstAsync(cancellationToken);

    private async Task<MemberNotificationSnapshot?> GetMemberSnapshotAsync(
        Guid organizationId,
        Guid? memberId,
        CancellationToken cancellationToken)
    {
        if (memberId is null)
        {
            return null;
        }

        return await dbContext.OrganizationMembers
            .AsNoTracking()
            .Where(member => member.OrganizationId == organizationId && member.Id == memberId)
            .Select(member => new MemberNotificationSnapshot(
                member.UserId,
                member.User.DisplayName))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<MemberNotificationSnapshot> GetActorSnapshotAsync(
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var membership = organizationContext.Membership;
        var snapshot = await GetMemberSnapshotAsync(organizationId, membership.Id, cancellationToken);

        return snapshot ?? new MemberNotificationSnapshot(membership.UserId, "A teammate");
    }

    private async Task<IssueNotificationSnapshot?> GetIssueNotificationSnapshotAsync(
        Guid organizationId,
        Guid issueId,
        CancellationToken cancellationToken) =>
        await dbContext.Issues
            .AsNoTracking()
            .Where(issue => issue.OrganizationId == organizationId && issue.Id == issueId)
            .Select(issue => new IssueNotificationSnapshot(
                issue.ProjectId,
                issue.Project.Key + "-" + issue.Number,
                issue.Title,
                issue.Assignee == null ? null : issue.Assignee.UserId))
            .FirstOrDefaultAsync(cancellationToken);

    private static string FormatIssueKey(string projectKey, int issueNumber) =>
        $"{projectKey}-{issueNumber}";

    private static string? FormatDate(DateOnly? date) =>
        date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static ServiceResult<T, IssueFailure> Success<T>(T value) =>
        ServiceResult<T, IssueFailure>.Success(value, IssueFailure.None);

    private static ServiceResult<T, IssueFailure> Failure<T>(IssueFailure failure) =>
        ServiceResult<T, IssueFailure>.Failed(failure);

    private sealed record MemberNotificationSnapshot(
        Guid UserId,
        string DisplayName);

    private sealed record IssueNotificationSnapshot(
        Guid ProjectId,
        string IssueKey,
        string IssueTitle,
        Guid? AssigneeUserId);
}
