using Microsoft.EntityFrameworkCore;
using TaskOps.Application.Modules.Issues;
using TaskOps.Application.Modules.Organizations.Access;
using TaskOps.Application.SharedKernel.Api;
using TaskOps.Domain.Modules.Issues;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Infrastructure.Modules.Issues;

internal sealed class IssueCommentService(
    TaskOpsDbContext dbContext,
    IOrganizationContext organizationContext,
    TimeProvider timeProvider,
    IssueActivityWriter activityWriter)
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
        var issueExists = await dbContext.Issues
            .AsNoTracking()
            .AnyAsync(issue => issue.OrganizationId == organizationId && issue.Id == issueId, cancellationToken);
        if (!issueExists)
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

    private static ServiceResult<T, IssueFailure> Success<T>(T value) =>
        ServiceResult<T, IssueFailure>.Success(value, IssueFailure.None);

    private static ServiceResult<T, IssueFailure> Failure<T>(IssueFailure failure) =>
        ServiceResult<T, IssueFailure>.Failed(failure);
}
