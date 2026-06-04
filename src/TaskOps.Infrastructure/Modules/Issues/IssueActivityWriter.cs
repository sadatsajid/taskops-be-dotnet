using TaskOps.Application.Modules.Organizations.Access;
using TaskOps.Domain.Modules.Issues;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Infrastructure.Modules.Issues;

internal sealed class IssueActivityWriter(
    TaskOpsDbContext dbContext,
    IOrganizationContext organizationContext,
    TimeProvider timeProvider)
{
    public IssueActivity Add(
        Guid organizationId,
        Guid issueId,
        IssueActivityType type,
        string? field = null,
        string? oldValue = null,
        string? newValue = null,
        Guid? commentId = null)
    {
        var activity = new IssueActivity
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            IssueId = issueId,
            ActorMemberId = organizationContext.Membership.Id,
            Type = type,
            Field = field,
            OldValue = oldValue,
            NewValue = newValue,
            CommentId = commentId,
            CreatedAt = timeProvider.GetUtcNow()
        };

        dbContext.IssueActivities.Add(activity);

        return activity;
    }
}
