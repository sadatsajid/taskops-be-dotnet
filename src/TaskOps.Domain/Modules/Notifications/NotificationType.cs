namespace TaskOps.Domain.Modules.Notifications;

public enum NotificationType
{
    IssueAssigned,
    IssueStatusChanged,
    IssueCommentMention,
    WatchedIssueComment,
    IssueDueDateReminder
}
