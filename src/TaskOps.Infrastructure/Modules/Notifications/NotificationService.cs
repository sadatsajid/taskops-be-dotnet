using Microsoft.EntityFrameworkCore;
using TaskOps.Application.Modules.Notifications;
using TaskOps.Application.SharedKernel.Api;
using TaskOps.Application.SharedKernel.Security;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Infrastructure.Modules.Notifications;

internal sealed class NotificationService(
    TaskOpsDbContext dbContext,
    ICurrentUserService currentUser,
    TimeProvider timeProvider) : INotificationService
{
    private static readonly object Empty = new();

    public async Task<ServiceResult<PagedResponse<NotificationResponse>, NotificationFailure>> ListUnreadAsync(
        PageRequest page,
        CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Failure<PagedResponse<NotificationResponse>>(NotificationFailure.Unauthorized);
        }

        var limit = page.SafeLimit;
        var offset = page.SafeOffset;
        var rows = await dbContext.Notifications
            .AsNoTracking()
            .Where(notification => notification.RecipientUserId == userId && notification.ReadAt == null)
            .Where(notification => dbContext.OrganizationMembers.Any(member =>
                member.OrganizationId == notification.OrganizationId &&
                member.UserId == userId))
            .OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .Skip(offset)
            .Take(limit + 1)
            .Select(notification => new NotificationResponse(
                notification.Id,
                notification.OrganizationId,
                notification.ProjectId,
                notification.IssueId,
                notification.Type.ToString(),
                notification.Title,
                notification.Body,
                notification.CreatedAt,
                notification.ReadAt))
            .ToListAsync(cancellationToken);

        return Success(new PagedResponse<NotificationResponse>(
            rows.Take(limit).ToList(),
            offset,
            limit,
            rows.Count > limit));
    }

    public async Task<ServiceResult<object, NotificationFailure>> MarkReadAsync(
        Guid notificationId,
        CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Failure<object>(NotificationFailure.Unauthorized);
        }

        var notification = await dbContext.Notifications
            .Where(notification => notification.Id == notificationId && notification.RecipientUserId == userId)
            .Where(notification => dbContext.OrganizationMembers.Any(member =>
                member.OrganizationId == notification.OrganizationId &&
                member.UserId == userId))
            .FirstOrDefaultAsync(cancellationToken);
        if (notification is null)
        {
            return Failure<object>(NotificationFailure.NotFound);
        }

        notification.ReadAt ??= timeProvider.GetUtcNow();
        await dbContext.SaveChangesAsync(cancellationToken);

        return Success(Empty);
    }

    private static ServiceResult<T, NotificationFailure> Success<T>(T value) =>
        ServiceResult<T, NotificationFailure>.Success(value, NotificationFailure.None);

    private static ServiceResult<T, NotificationFailure> Failure<T>(NotificationFailure failure) =>
        ServiceResult<T, NotificationFailure>.Failed(failure);
}
