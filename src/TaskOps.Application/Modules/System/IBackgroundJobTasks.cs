namespace TaskOps.Application.Modules.System;

public interface IRefreshTokenCleanupJob
{
    Task RunAsync();
}

public interface INotificationDispatchJob
{
    Task RunAsync();
}

public interface IDueDateReminderJob
{
    Task RunAsync();
}
