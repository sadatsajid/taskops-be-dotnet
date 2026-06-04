using Microsoft.Extensions.Logging;
using TaskOps.Application.Modules.Notifications;

namespace TaskOps.Infrastructure.Modules.Notifications;

internal sealed class MockNotificationEmailSender(
    ILogger<MockNotificationEmailSender> logger) : INotificationEmailSender
{
    public Task SendAsync(NotificationEmailMessage message, CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Mock notification email for user {RecipientUserId}: {Title}",
            message.RecipientUserId,
            message.Title);

        return Task.CompletedTask;
    }
}
