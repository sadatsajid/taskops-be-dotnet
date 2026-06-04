using TaskOps.Api.Shared.Api;
using TaskOps.Application.Modules.Notifications;
using TaskOps.Application.SharedKernel.Api;

namespace TaskOps.Api.Modules.Notifications;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/notifications")
            .WithTags("Notifications")
            .RequireAuthorization();

        group.MapGet("/unread", ListUnreadAsync)
            .WithName("ListUnreadNotifications");

        group.MapPatch("/{notificationId:guid}/read", MarkReadAsync)
            .WithName("MarkNotificationRead");

        return endpoints;
    }

    private static async Task<IResult> ListUnreadAsync(
        [AsParameters] PageRequest page,
        INotificationService notificationService,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await notificationService.ListUnreadAsync(page, cancellationToken);
        return EndpointResults.OkOrFailure(result, NotificationFailure.None, httpContext, ToFailureResult);
    }

    private static async Task<IResult> MarkReadAsync(
        Guid notificationId,
        INotificationService notificationService,
        CancellationToken cancellationToken)
    {
        var result = await notificationService.MarkReadAsync(notificationId, cancellationToken);
        return EndpointResults.NoContentOrFailure(result, NotificationFailure.None, ToFailureResult);
    }

    private static IResult ToFailureResult<T>(ServiceResult<T, NotificationFailure> result)
    {
        return result.Failure switch
        {
            NotificationFailure.Unauthorized => EndpointResults.Unauthorized(),
            NotificationFailure.NotFound => EndpointResults.NotFound(),
            _ => EndpointResults.InternalServerError()
        };
    }
}
