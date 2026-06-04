using Microsoft.EntityFrameworkCore;
using TaskOps.Application.Modules.Notifications;
using TaskOps.Application.Modules.System;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Infrastructure.Modules.System;

internal sealed class NotificationDispatchJob(
    TaskOpsDbContext dbContext,
    TimeProvider timeProvider,
    INotificationEmailSender emailSender) : INotificationDispatchJob
{
    private const int BatchSize = 100;

    public async Task RunAsync()
    {
        var notifications = await dbContext.Notifications
            .Include(notification => notification.RecipientUser)
            .Where(notification => notification.EmailDispatchedAt == null)
            .Where(notification => dbContext.OrganizationMembers.Any(member =>
                member.OrganizationId == notification.OrganizationId &&
                member.UserId == notification.RecipientUserId))
            .OrderBy(notification => notification.CreatedAt)
            .ThenBy(notification => notification.Id)
            .Take(BatchSize)
            .ToListAsync();

        var now = timeProvider.GetUtcNow();

        foreach (var notification in notifications)
        {
            await emailSender.SendAsync(
                new NotificationEmailMessage(
                    notification.RecipientUserId,
                    notification.RecipientUser.Email,
                    notification.Title,
                    notification.Body),
                CancellationToken.None);

            notification.EmailDispatchedAt = now;
        }

        await dbContext.SaveChangesAsync();
    }
}
