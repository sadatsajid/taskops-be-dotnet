namespace TaskOps.Application.Modules.Notifications;

public interface INotificationEmailSender
{
    Task SendAsync(NotificationEmailMessage message, CancellationToken cancellationToken);
}

public sealed record NotificationEmailMessage(
    Guid RecipientUserId,
    string RecipientEmail,
    string Title,
    string Body);
