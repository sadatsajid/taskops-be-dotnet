using TaskOps.Api.Modules;
using TaskOps.Api.Infrastructure;
using TaskOps.Api.Infrastructure.BackgroundJobs;
using TaskOps.Infrastructure;
using TaskOps.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddTaskOpsApi(builder.Configuration)
    .AddTaskOpsInfrastructure(builder.Configuration)
    .AddTaskOpsBackgroundJobs(builder.Configuration)
    .AddTaskOpsOpenApi();

var app = builder.Build();

await app.Services.InitializeDatabaseAsync(app.Environment);

app.UseTaskOpsApi();
app.UseTaskOpsBackgroundJobs();

app.MapTaskOpsEndpoints();

app.Run();

public partial class Program;
