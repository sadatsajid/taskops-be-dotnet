using Microsoft.EntityFrameworkCore;
using TaskOps.Application.Modules.Issues;
using TaskOps.Application.Modules.Organizations.Access;
using TaskOps.Application.SharedKernel.Api;
using TaskOps.Application.SharedKernel.Events;
using TaskOps.Domain.Modules.Issues;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Infrastructure.Modules.Issues;

internal sealed class IssueCommentService(
    TaskOpsDbContext dbContext,
    IOrganizationContext organizationContext,
    TimeProvider timeProvider,
    IssueActivityWriter activityWriter,
    IApplicationEventPublisher eventPublisher)
{
    private static readonly object Empty = new();

    public async Task<ServiceResult<PagedResponse<IssueCommentResponse>, IssueFailure>> ListAsync(
        Guid organizationId,
        Guid issueId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var response = await IssueQueries.ListCommentsAsync(dbContext, organizationId, issueId, page, cancellationToken);

        return response is null
            ? Failure<PagedResponse<IssueCommentResponse>>(IssueFailure.NotFound)
            : Success(response);
    }

    public async Task<ServiceResult<IssueCommentResponse, IssueFailure>> CreateAsync(
        Guid organizationId,
        Guid issueId,
        CreateIssueCommentRequest request,
        CancellationToken cancellationToken)
    {
        var issue = await dbContext.Issues
            .AsNoTracking()
            .Where(issue => issue.OrganizationId == organizationId && issue.Id == issueId)
            .Select(issue => new IssueCommentNotificationSnapshot(
                issue.ProjectId,
                issue.Project.Key + "-" + issue.Number,
                issue.Title))
            .FirstOrDefaultAsync(cancellationToken);
        if (issue is null)
        {
            return Failure<IssueCommentResponse>(IssueFailure.NotFound);
        }

        var comment = new IssueComment
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            IssueId = issueId,
            AuthorMemberId = organizationContext.Membership.Id,
            Body = request.Body!.Trim()
        };

        dbContext.IssueComments.Add(comment);
        activityWriter.Add(
            organizationId,
            issueId,
            IssueActivityType.CommentAdded,
            "comment",
            commentId: comment.Id);

        var actor = await GetActorSnapshotAsync(organizationId, cancellationToken);
        await eventPublisher.PublishAsync(
            new IssueCommentAddedEvent(
                organizationId,
                issue.ProjectId,
                issueId,
                comment.Id,
                issue.IssueKey,
                issue.IssueTitle,
                actor.UserId,
                actor.DisplayName,
                comment.Body),
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        return await LoadCommentResponseAsync(organizationId, issueId, comment.Id, cancellationToken);
    }

    public async Task<ServiceResult<IssueCommentResponse, IssueFailure>> UpdateAsync(
        Guid organizationId,
        Guid issueId,
        Guid commentId,
        UpdateIssueCommentRequest request,
        CancellationToken cancellationToken)
    {
        var comment = await dbContext.IssueComments.FirstOrDefaultAsync(
            comment =>
                comment.OrganizationId == organizationId &&
                comment.IssueId == issueId &&
                comment.Id == commentId &&
                comment.DeletedAt == null,
            cancellationToken);
        if (comment is null)
        {
            return Failure<IssueCommentResponse>(IssueFailure.NotFound);
        }

        if (!CanModifyComment(comment.AuthorMemberId))
        {
            return Failure<IssueCommentResponse>(IssueFailure.Forbidden);
        }

        var body = request.Body!.Trim();
        if (comment.Body != body)
        {
            comment.Body = body;
            activityWriter.Add(
                organizationId,
                issueId,
                IssueActivityType.CommentEdited,
                "comment",
                commentId: commentId);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return await LoadCommentResponseAsync(organizationId, issueId, commentId, cancellationToken);
    }

    public async Task<ServiceResult<object, IssueFailure>> DeleteAsync(
        Guid organizationId,
        Guid issueId,
        Guid commentId,
        CancellationToken cancellationToken)
    {
        var comment = await dbContext.IssueComments.FirstOrDefaultAsync(
            comment =>
                comment.OrganizationId == organizationId &&
                comment.IssueId == issueId &&
                comment.Id == commentId &&
                comment.DeletedAt == null,
            cancellationToken);
        if (comment is null)
        {
            return Failure<object>(IssueFailure.NotFound);
        }

        if (!CanModifyComment(comment.AuthorMemberId))
        {
            return Failure<object>(IssueFailure.Forbidden);
        }

        comment.DeletedAt = timeProvider.GetUtcNow();
        comment.DeletedByMemberId = organizationContext.Membership.Id;
        activityWriter.Add(
            organizationId,
            issueId,
            IssueActivityType.CommentDeleted,
            "comment",
            commentId: commentId);

        await dbContext.SaveChangesAsync(cancellationToken);

        return Success(Empty);
    }

    private async Task<ServiceResult<IssueCommentResponse, IssueFailure>> LoadCommentResponseAsync(
        Guid organizationId,
        Guid issueId,
        Guid commentId,
        CancellationToken cancellationToken)
    {
        var response = await IssueQueries.GetCommentAsync(dbContext, organizationId, issueId, commentId, cancellationToken);

        return response is null
            ? Failure<IssueCommentResponse>(IssueFailure.NotFound)
            : Success(response);
    }

    private bool CanModifyComment(Guid authorMemberId)
    {
        var membership = organizationContext.Membership;
        return membership.Id == authorMemberId || IssueAccessPolicy.CanManageIssues(membership.Role);
    }

    private async Task<MemberNotificationSnapshot> GetActorSnapshotAsync(
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var membership = organizationContext.Membership;
        var snapshot = await dbContext.OrganizationMembers
            .AsNoTracking()
            .Where(member => member.OrganizationId == organizationId && member.Id == membership.Id)
            .Select(member => new MemberNotificationSnapshot(
                member.UserId,
                member.User.DisplayName))
            .FirstOrDefaultAsync(cancellationToken);

        return snapshot ?? new MemberNotificationSnapshot(membership.UserId, "A teammate");
    }

    private static ServiceResult<T, IssueFailure> Success<T>(T value) =>
        ServiceResult<T, IssueFailure>.Success(value, IssueFailure.None);

    private static ServiceResult<T, IssueFailure> Failure<T>(IssueFailure failure) =>
        ServiceResult<T, IssueFailure>.Failed(failure);

    private sealed record IssueCommentNotificationSnapshot(
        Guid ProjectId,
        string IssueKey,
        string IssueTitle);

    private sealed record MemberNotificationSnapshot(
        Guid UserId,
        string DisplayName);
}
