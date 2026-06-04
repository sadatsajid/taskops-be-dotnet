using TaskOps.Domain.Modules.Identity;
using TaskOps.Domain.Modules.Issues;
using TaskOps.Domain.Modules.Organizations;
using TaskOps.Domain.Modules.Projects;

namespace TaskOps.Domain.Modules.Notifications;

public sealed class Notification
{
    public Guid Id { get; set; }

    public Guid RecipientUserId { get; set; }

    public User RecipientUser { get; set; } = null!;

    public Guid OrganizationId { get; set; }

    public Organization Organization { get; set; } = null!;

    public Guid? ProjectId { get; set; }

    public Project? Project { get; set; }

    public Guid? IssueId { get; set; }

    public Issue? Issue { get; set; }

    public NotificationType Type { get; set; }

    public Guid SourceId { get; set; }

    public required string Title { get; set; }

    public required string Body { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ReadAt { get; set; }

    public DateTimeOffset? EmailDispatchedAt { get; set; }
}
