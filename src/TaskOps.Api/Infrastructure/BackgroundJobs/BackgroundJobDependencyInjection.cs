using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.Extensions.Options;
using TaskOps.Application.Modules.System;

namespace TaskOps.Api.Infrastructure.BackgroundJobs;

public static class BackgroundJobDependencyInjection
{
    public static IServiceCollection AddTaskOpsBackgroundJobs(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<BackgroundJobOptions>(configuration.GetSection(BackgroundJobOptions.SectionName));

        var options = configuration
            .GetSection(BackgroundJobOptions.SectionName)
            .Get<BackgroundJobOptions>() ?? new BackgroundJobOptions();
        if (!options.Enabled)
        {
            return services;
        }

        var connectionString = configuration.GetConnectionString("TaskOpsDatabase");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:TaskOpsDatabase is required when background jobs are enabled.");
        }

        services.AddHangfire((_, hangfireConfiguration) => hangfireConfiguration
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(connectionString)));
        services.AddHangfireServer();

        return services;
    }

    public static WebApplication UseTaskOpsBackgroundJobs(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<BackgroundJobOptions>>().Value;
        if (!options.Enabled)
        {
            return app;
        }

        if (options.DashboardEnabled && app.Environment.IsDevelopment())
        {
            app.UseHangfireDashboard("/hangfire", new DashboardOptions
            {
                Authorization = [new HangfireDashboardAuthorizationFilter(app.Environment)]
            });
        }

        RecurringJob.AddOrUpdate<IRefreshTokenCleanupJob>(
            "refresh-token-cleanup",
            job => job.RunAsync(),
            Cron.Daily(2));
        RecurringJob.AddOrUpdate<IDueDateReminderJob>(
            "due-date-reminders",
            job => job.RunAsync(),
            Cron.Daily(8));
        RecurringJob.AddOrUpdate<INotificationDispatchJob>(
            "notification-dispatch",
            job => job.RunAsync(),
            Cron.Minutely);

        return app;
    }
}
