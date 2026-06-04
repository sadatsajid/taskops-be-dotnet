namespace TaskOps.Application.Modules.Notifications;

public sealed record NotificationResponse(
    Guid Id,
    Guid OrganizationId,
    Guid? ProjectId,
    Guid? IssueId,
    string Type,
    string Title,
    string Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);
