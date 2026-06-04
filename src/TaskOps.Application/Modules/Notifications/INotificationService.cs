using TaskOps.Application.SharedKernel.Api;

namespace TaskOps.Application.Modules.Notifications;

public interface INotificationService
{
    Task<ServiceResult<PagedResponse<NotificationResponse>, NotificationFailure>> ListUnreadAsync(
        PageRequest page,
        CancellationToken cancellationToken);

    Task<ServiceResult<object, NotificationFailure>> MarkReadAsync(
        Guid notificationId,
        CancellationToken cancellationToken);
}
