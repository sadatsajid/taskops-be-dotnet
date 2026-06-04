using Microsoft.Extensions.DependencyInjection;
using TaskOps.Application.SharedKernel.Events;

namespace TaskOps.Infrastructure.Modules.Notifications;

internal sealed class ApplicationEventPublisher(IServiceProvider serviceProvider) : IApplicationEventPublisher
{
    public async Task PublishAsync<TEvent>(TEvent applicationEvent, CancellationToken cancellationToken)
        where TEvent : IApplicationEvent
    {
        var handlers = serviceProvider.GetServices<IApplicationEventHandler<TEvent>>();

        foreach (var handler in handlers)
        {
            await handler.HandleAsync(applicationEvent, cancellationToken);
        }
    }
}
