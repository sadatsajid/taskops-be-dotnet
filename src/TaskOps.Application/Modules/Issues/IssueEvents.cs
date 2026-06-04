using TaskOps.Application.SharedKernel.Events;

namespace TaskOps.Application.Modules.Issues;

public sealed record IssueAssignedEvent(
    Guid OrganizationId,
    Guid ProjectId,
    Guid IssueId,
    Guid SourceId,
    string IssueKey,
    string IssueTitle,
    Guid ActorUserId,
    string ActorDisplayName,
    Guid AssigneeUserId) : IApplicationEvent;

public sealed record IssueStatusChangedEvent(
    Guid OrganizationId,
    Guid ProjectId,
    Guid IssueId,
    Guid SourceId,
    string IssueKey,
    string IssueTitle,
    Guid ActorUserId,
    string ActorDisplayName,
    Guid? AssigneeUserId,
    string OldStatus,
    string NewStatus) : IApplicationEvent;

public sealed record IssueCommentAddedEvent(
    Guid OrganizationId,
    Guid ProjectId,
    Guid IssueId,
    Guid CommentId,
    string IssueKey,
    string IssueTitle,
    Guid AuthorUserId,
    string AuthorDisplayName,
    string Body) : IApplicationEvent;
