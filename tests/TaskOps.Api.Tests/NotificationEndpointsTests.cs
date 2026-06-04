using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using TaskOps.Api.Tests.Infrastructure;
using TaskOps.Application.Modules.Issues;
using TaskOps.Application.Modules.Notifications;
using TaskOps.Application.SharedKernel.Api;

namespace TaskOps.Api.Tests;

public sealed class NotificationEndpointsTests(TaskOpsApiFactory factory)
    : IntegrationTestBase(factory),
        IClassFixture<TaskOpsApiFactory>
{
    private readonly TaskOpsApiFactory _factory = factory;

    [Fact]
    public async Task AssigningIssue_CreatesUnreadNotificationAndCanMarkRead()
    {
        var ownerClient = _factory.CreateClient();
        var owner = await ownerClient.RegisterAsync($"notification-owner-{Guid.NewGuid():N}@example.com", "Notification Owner");
        ownerClient.Authorize(owner);
        var organization = await ownerClient.CreateOrganizationAsync("Notification Assignment Organization");
        var project = await ownerClient.CreateProjectAsync(organization.Id);
        var issue = await ownerClient.CreateIssueAsync(organization.Id, project.Id);

        var developerClient = _factory.CreateClient();
        var developer = await developerClient.RegisterAsync($"notification-developer-{Guid.NewGuid():N}@example.com", "Notification Developer");
        var developerMember = await ownerClient.AddMemberAsync(organization.Id, developer.CurrentUser.Email, "Developer");
        developerClient.Authorize(developer);

        var assignResponse = await ownerClient.PutAsJsonAsync(
            $"/api/organizations/{organization.Id}/issues/{issue.Id}/assignment",
            new AssignIssueRequest(developerMember.Id));

        assignResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var unread = await ListUnreadAsync(developerClient);
        var notification = unread.Items.Should().ContainSingle(item => item.Type == "IssueAssigned").Subject;
        notification.OrganizationId.Should().Be(organization.Id);
        notification.ProjectId.Should().Be(project.Id);
        notification.IssueId.Should().Be(issue.Id);
        notification.Title.Should().Contain(issue.Key);

        var markReadResponse = await developerClient.PatchAsync(
            $"/api/notifications/{notification.Id}/read",
            content: null);

        markReadResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var afterRead = await ListUnreadAsync(developerClient);
        afterRead.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task StatusChange_NotifiesAssigneeButSuppressesSelfNotification()
    {
        var ownerClient = _factory.CreateClient();
        var owner = await ownerClient.RegisterAsync($"status-owner-{Guid.NewGuid():N}@example.com", "Status Owner");
        ownerClient.Authorize(owner);
        var organization = await ownerClient.CreateOrganizationAsync("Notification Status Organization");
        var project = await ownerClient.CreateProjectAsync(organization.Id);

        var developerClient = _factory.CreateClient();
        var developer = await developerClient.RegisterAsync($"status-developer-{Guid.NewGuid():N}@example.com", "Status Developer");
        var developerMember = await ownerClient.AddMemberAsync(organization.Id, developer.CurrentUser.Email, "Developer");
        developerClient.Authorize(developer);

        var issue = await ownerClient.CreateIssueAsync(organization.Id, project.Id, assigneeId: developerMember.Id);
        var assignedNotification = (await ListUnreadAsync(developerClient)).Items
            .Should()
            .ContainSingle(item => item.Type == "IssueAssigned")
            .Subject;
        await developerClient.PatchAsync($"/api/notifications/{assignedNotification.Id}/read", content: null);

        var ownerStatusResponse = await ownerClient.PutAsJsonAsync(
            $"/api/organizations/{organization.Id}/issues/{issue.Id}/status",
            new ChangeIssueStatusRequest("InProgress"));

        ownerStatusResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var statusNotification = (await ListUnreadAsync(developerClient)).Items
            .Should()
            .ContainSingle(item => item.Type == "IssueStatusChanged")
            .Subject;
        statusNotification.Title.Should().Contain("InProgress");
        await developerClient.PatchAsync($"/api/notifications/{statusNotification.Id}/read", content: null);

        var selfStatusResponse = await developerClient.PutAsJsonAsync(
            $"/api/organizations/{organization.Id}/issues/{issue.Id}/status",
            new ChangeIssueStatusRequest("InReview"));

        selfStatusResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterSelfChange = await ListUnreadAsync(developerClient);
        afterSelfChange.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Comment_CreatesMentionAndWatchedIssueNotifications()
    {
        var ownerClient = _factory.CreateClient();
        var owner = await ownerClient.RegisterAsync($"comment-notification-owner-{Guid.NewGuid():N}@example.com", "Comment Notification Owner");
        ownerClient.Authorize(owner);
        var organization = await ownerClient.CreateOrganizationAsync("Notification Comment Organization");
        var project = await ownerClient.CreateProjectAsync(organization.Id);
        var issue = await ownerClient.CreateIssueAsync(organization.Id, project.Id);

        var authorClient = _factory.CreateClient();
        var author = await authorClient.RegisterAsync($"comment-author-{Guid.NewGuid():N}@example.com", "Comment Author");
        await ownerClient.AddMemberAsync(organization.Id, author.CurrentUser.Email, "Developer");
        authorClient.Authorize(author);

        var mentionedClient = _factory.CreateClient();
        var mentioned = await mentionedClient.RegisterAsync($"comment-mentioned-{Guid.NewGuid():N}@example.com", "Comment Mentioned");
        await ownerClient.AddMemberAsync(organization.Id, mentioned.CurrentUser.Email, "Developer");
        mentionedClient.Authorize(mentioned);

        var watcherClient = _factory.CreateClient();
        var watcher = await watcherClient.RegisterAsync($"comment-watcher-{Guid.NewGuid():N}@example.com", "Comment Watcher");
        await ownerClient.AddMemberAsync(organization.Id, watcher.CurrentUser.Email, "Developer");
        watcherClient.Authorize(watcher);

        var watchResponse = await watcherClient.PutAsync(
            $"/api/organizations/{organization.Id}/issues/{issue.Id}/watch",
            content: null);
        watchResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var commentResponse = await authorClient.PostAsJsonAsync(
            $"/api/organizations/{organization.Id}/issues/{issue.Id}/comments",
            new CreateIssueCommentRequest($"Please review this, @{mentioned.CurrentUser.Email}."));

        commentResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var mentionedUnread = await ListUnreadAsync(mentionedClient);
        mentionedUnread.Items.Should().ContainSingle(item => item.Type == "IssueCommentMention");

        var watcherUnread = await ListUnreadAsync(watcherClient);
        watcherUnread.Items.Should().ContainSingle(item => item.Type == "WatchedIssueComment");

        var authorUnread = await ListUnreadAsync(authorClient);
        authorUnread.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task RemovedOrganizationMember_CannotReadOldOrganizationNotifications()
    {
        var ownerClient = _factory.CreateClient();
        var owner = await ownerClient.RegisterAsync($"removed-owner-{Guid.NewGuid():N}@example.com", "Removed Owner");
        ownerClient.Authorize(owner);
        var organization = await ownerClient.CreateOrganizationAsync("Notification Removal Organization");
        var project = await ownerClient.CreateProjectAsync(organization.Id);
        var issue = await ownerClient.CreateIssueAsync(organization.Id, project.Id);

        var developerClient = _factory.CreateClient();
        var developer = await developerClient.RegisterAsync($"removed-developer-{Guid.NewGuid():N}@example.com", "Removed Developer");
        var developerMember = await ownerClient.AddMemberAsync(organization.Id, developer.CurrentUser.Email, "Developer");
        developerClient.Authorize(developer);

        var assignResponse = await ownerClient.PutAsJsonAsync(
            $"/api/organizations/{organization.Id}/issues/{issue.Id}/assignment",
            new AssignIssueRequest(developerMember.Id));
        assignResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ListUnreadAsync(developerClient)).Items.Should().ContainSingle(item => item.Type == "IssueAssigned");

        var removeResponse = await ownerClient.DeleteAsync(
            $"/api/organizations/{organization.Id}/members/{developerMember.Id}");
        removeResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var afterRemoval = await ListUnreadAsync(developerClient);
        afterRemoval.Items.Should().BeEmpty();
    }

    private static async Task<PagedResponse<NotificationResponse>> ListUnreadAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<ApiResponseEnvelope<PagedResponse<NotificationResponse>>>(
            "/api/notifications/unread");

        return response!.Data;
    }
}
