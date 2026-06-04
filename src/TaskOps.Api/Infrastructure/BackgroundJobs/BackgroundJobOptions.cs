namespace TaskOps.Api.Infrastructure.BackgroundJobs;

public sealed class BackgroundJobOptions
{
    public const string SectionName = "BackgroundJobs";

    public bool Enabled { get; set; }

    public bool DashboardEnabled { get; set; }
}
