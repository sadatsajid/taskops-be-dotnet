using System.Net;
using Hangfire.Dashboard;

namespace TaskOps.Api.Infrastructure.BackgroundJobs;

internal sealed class HangfireDashboardAuthorizationFilter(IHostEnvironment environment) : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var httpContext = context.GetHttpContext();

        return environment.IsDevelopment() && IsLocalRequest(httpContext);
    }

    private static bool IsLocalRequest(HttpContext httpContext)
    {
        var remoteIp = httpContext.Connection.RemoteIpAddress;
        var localIp = httpContext.Connection.LocalIpAddress;

        return remoteIp is null ||
            localIp is not null && remoteIp.Equals(localIp) ||
            IPAddress.IsLoopback(remoteIp);
    }
}
