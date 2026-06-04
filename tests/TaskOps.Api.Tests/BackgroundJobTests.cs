using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskOps.Api.Tests.Infrastructure;
using TaskOps.Application.Modules.System;
using TaskOps.Domain.Modules.Notifications;
using TaskOps.Infrastructure.Persistence;

namespace TaskOps.Api.Tests;

public sealed class BackgroundJobTests(TaskOpsApiFactory factory)
    : IntegrationTestBase(factory),
        IClassFixture<TaskOpsApiFactory>
{
    private readonly TaskOpsApiFactory _factory = factory;

    [Fact]
    public async Task NotificationDispatchJob_MarksPendingNotificationsAsDispatched()
    {
        var ownerClient = _factory.CreateClient();
        var owner = await ownerClient.RegisterAsync($"dispatch-owner-{Guid.NewGuid():N}@example.com", "Dispatch Owner");
        ownerClient.Authorize(owner);
        var organization = await ownerClient.CreateOrganizationAsync("Dispatch Job Organization");
        var project = await ownerClient.CreateProjectAsync(organization.Id);
        var issue = await ownerClient.CreateIssueAsync(organization.Id, project.Id);

        var developerClient = _factory.CreateClient();
        var developer = await developerClient.RegisterAsync($"dispatch-developer-{Guid.NewGuid():N}@example.com", "Dispatch Developer");
        var developerMember = await ownerClient.AddMemberAsync(organization.Id, developer.CurrentUser.Email, "Developer");

        var assignResponse = await ownerClient.PutAsJsonAsync(
            $"/api/organizations/{organization.Id}/issues/{issue.Id}/assignment",
            new TaskOps.Application.Modules.Issues.AssignIssueRequest(developerMember.Id));
        assignResponse.EnsureSuccessStatusCode();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<TaskOpsDbContext>();
            var notification = await dbContext.Notifications.SingleAsync(notification =>
                notification.RecipientUserId == developer.CurrentUser.Id &&
                notification.Type == NotificationType.IssueAssigned);
            notification.EmailDispatchedAt.Should().BeNull();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var job = scope.ServiceProvider.GetRequiredService<INotificationDispatchJob>();
            await job.RunAsync();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<TaskOpsDbContext>();
            var notification = await dbContext.Notifications.SingleAsync(notification =>
                notification.RecipientUserId == developer.CurrentUser.Id &&
                notification.Type == NotificationType.IssueAssigned);
            notification.EmailDispatchedAt.Should().NotBeNull();
        }
    }

    [Fact]
    public async Task DueDateReminderJob_CreatesSingleReminderForAssignedIssueDueTomorrow()
    {
        var ownerClient = _factory.CreateClient();
        var owner = await ownerClient.RegisterAsync($"due-owner-{Guid.NewGuid():N}@example.com", "Due Owner");
        ownerClient.Authorize(owner);
        var organization = await ownerClient.CreateOrganizationAsync("Due Date Job Organization");
        var project = await ownerClient.CreateProjectAsync(organization.Id);

        var developerClient = _factory.CreateClient();
        var developer = await developerClient.RegisterAsync($"due-developer-{Guid.NewGuid():N}@example.com", "Due Developer");
        var developerMember = await ownerClient.AddMemberAsync(organization.Id, developer.CurrentUser.Email, "Developer");

        var dueTomorrow = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime).AddDays(1);
        var issue = await ownerClient.CreateIssueAsync(
            organization.Id,
            project.Id,
            title: "Reminder issue",
            assigneeId: developerMember.Id,
            dueDate: dueTomorrow);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var job = scope.ServiceProvider.GetRequiredService<IDueDateReminderJob>();
            await job.RunAsync();
            await job.RunAsync();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<TaskOpsDbContext>();
            var reminders = await dbContext.Notifications
                .Where(notification =>
                    notification.RecipientUserId == developer.CurrentUser.Id &&
                    notification.IssueId == issue.Id &&
                    notification.Type == NotificationType.IssueDueDateReminder)
                .ToListAsync();

            reminders.Should().ContainSingle();
            reminders[0].Title.Should().Contain(issue.Key);
        }
    }

    [Fact]
    public async Task RefreshTokenCleanupJob_RemovesExpiredRefreshTokens()
    {
        var client = _factory.CreateClient();
        var auth = await client.RegisterAsync($"cleanup-token-{Guid.NewGuid():N}@example.com", "Cleanup Token");

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<TaskOpsDbContext>();
            var refreshToken = await dbContext.RefreshTokens.SingleAsync(token => token.UserId == auth.CurrentUser.Id);
            refreshToken.ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1);
            await dbContext.SaveChangesAsync();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var job = scope.ServiceProvider.GetRequiredService<IRefreshTokenCleanupJob>();
            await job.RunAsync();
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<TaskOpsDbContext>();
            var exists = await dbContext.RefreshTokens.AnyAsync(token => token.UserId == auth.CurrentUser.Id);
            exists.Should().BeFalse();
        }
    }
}
