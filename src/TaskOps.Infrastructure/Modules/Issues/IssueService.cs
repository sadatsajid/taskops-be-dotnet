using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TaskOps.Application.Modules.Issues;
using TaskOps.Application.Modules.Organizations.Access;
using TaskOps.Application.SharedKernel.Api;
using TaskOps.Domain.Modules.Issues;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Infrastructure.Modules.Issues;

internal sealed class IssueService(
    TaskOpsDbContext dbContext,
    IOrganizationContext organizationContext,
    IssueCommentService issueComments,
    IssueActivityWriter activityWriter) : IIssueService
{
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

            if (request.AssigneeId is { } assigneeId && !await IsOrganizationMemberAsync(organizationId, assigneeId, cancellationToken))
            {
                return Failure<IssueResponse>(IssueFailure.AssigneeNotOrganizationMember);
            }

            var nextNumber = await IssueNumbering.GetNextNumberAsync(
                dbContext,
                organizationId,
                projectId.Value,
                cancellationToken);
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

        if (request.AssigneeId is { } assigneeId && !await IsOrganizationMemberAsync(organizationId, assigneeId, cancellationToken))
        {
            return Failure<IssueResponse>(IssueFailure.AssigneeNotOrganizationMember);
        }

        var changed = issue.AssigneeId != request.AssigneeId;
        var oldAssignee = changed
            ? await GetMemberDisplayValueAsync(organizationId, issue.AssigneeId, cancellationToken)
            : null;
        var newAssignee = changed
            ? await GetMemberDisplayValueAsync(organizationId, request.AssigneeId, cancellationToken)
            : null;

        issue.AssigneeId = request.AssigneeId;

        if (changed)
        {
            activityWriter.Add(
                organizationId,
                issueId,
                IssueActivityType.AssigneeChanged,
                "assignee",
                oldAssignee,
                newAssignee);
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
        issue.Status = status;

        if (oldStatus != status)
        {
            activityWriter.Add(
                organizationId,
                issueId,
                IssueActivityType.StatusChanged,
                "status",
                oldStatus.ToString(),
                status.ToString());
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

    private async Task<bool> IsOrganizationMemberAsync(
        Guid organizationId,
        Guid memberId,
        CancellationToken cancellationToken) =>
        await dbContext.OrganizationMembers.AnyAsync(
            member => member.OrganizationId == organizationId && member.Id == memberId,
            cancellationToken);

    private async Task<string?> GetMemberDisplayValueAsync(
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
            .Select(member => member.User.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static string? FormatDate(DateOnly? date) =>
        date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static ServiceResult<T, IssueFailure> Success<T>(T value) =>
        ServiceResult<T, IssueFailure>.Success(value, IssueFailure.None);

    private static ServiceResult<T, IssueFailure> Failure<T>(IssueFailure failure) =>
        ServiceResult<T, IssueFailure>.Failed(failure);
}
