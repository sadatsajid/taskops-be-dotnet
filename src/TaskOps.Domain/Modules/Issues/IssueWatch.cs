using TaskOps.Domain.Modules.Organizations;

namespace TaskOps.Domain.Modules.Issues;

public sealed class IssueWatch
{
    public Guid Id { get; set; }

    public Guid OrganizationId { get; set; }

    public Guid IssueId { get; set; }

    public Issue Issue { get; set; } = null!;

    public Guid WatcherMemberId { get; set; }

    public OrganizationMember Watcher { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }
}
