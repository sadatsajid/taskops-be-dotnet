using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaskOps.Application.Modules.Identity;
using TaskOps.Application.Modules.Issues;
using TaskOps.Application.Modules.Notifications;
using TaskOps.Application.Modules.Organizations;
using TaskOps.Application.Modules.Organizations.Access;
using TaskOps.Application.Modules.Projects;
using TaskOps.Application.Modules.System;
using TaskOps.Application.SharedKernel.Events;
using TaskOps.Domain.Modules.Identity;
using TaskOps.Infrastructure.Modules.Identity;
using TaskOps.Infrastructure.Modules.Issues;
using TaskOps.Infrastructure.Modules.Notifications;
using TaskOps.Infrastructure.Modules.Organizations;
using TaskOps.Infrastructure.Modules.Organizations.Access;
using TaskOps.Infrastructure.Modules.Projects;
using TaskOps.Infrastructure.Modules.System;
using TaskOps.Infrastructure.Persistence;
using TaskOps.Infrastructure.Security;

namespace TaskOps.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddTaskOpsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddTaskOpsPersistence(configuration);

        services.AddScoped<IOrganizationAccessService, OrganizationAccessService>();
        services.AddSingleton<IJwtSigningKeyProvider, JwtSigningKeyProvider>();

        services.AddAuthFeature();
        services.AddOrganizationFeature();
        services.AddProjectFeature();
        services.AddIssueFeature();
        services.AddNotificationFeature();
        services.AddSystemJobs();

        return services;
    }

    private static IServiceCollection AddAuthFeature(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<IValidator<RegisterRequest>, RegisterRequestValidator>();
        services.AddScoped<IValidator<LoginRequest>, LoginRequestValidator>();
        services.AddScoped<IValidator<RefreshTokenRequest>, RefreshTokenRequestValidator>();
        services.AddScoped<IValidator<LogoutRequest>, LogoutRequestValidator>();

        return services;
    }

    private static IServiceCollection AddOrganizationFeature(this IServiceCollection services)
    {
        services.AddScoped<IOrganizationService, OrganizationService>();
        services.AddScoped<IValidator<CreateOrganizationRequest>, CreateOrganizationRequestValidator>();
        services.AddScoped<IValidator<UpdateOrganizationRequest>, UpdateOrganizationRequestValidator>();
        services.AddScoped<IValidator<AddOrganizationMemberRequest>, AddOrganizationMemberRequestValidator>();
        services.AddScoped<IValidator<ChangeOrganizationMemberRoleRequest>, ChangeOrganizationMemberRoleRequestValidator>();

        return services;
    }

    private static IServiceCollection AddProjectFeature(this IServiceCollection services)
    {
        services.AddScoped<IProjectService, ProjectService>();
        services.AddScoped<IValidator<CreateProjectRequest>, CreateProjectRequestValidator>();
        services.AddScoped<IValidator<UpdateProjectRequest>, UpdateProjectRequestValidator>();

        return services;
    }

    private static IServiceCollection AddIssueFeature(this IServiceCollection services)
    {
        services.AddScoped<IIssueService, IssueService>();
        services.AddScoped<IssueActivityWriter>();
        services.AddScoped<IssueCommentService>();
        services.AddScoped<IValidator<IssueListQuery>, IssueListQueryValidator>();
        services.AddScoped<IValidator<CreateIssueRequest>, CreateIssueRequestValidator>();
        services.AddScoped<IValidator<UpdateIssueRequest>, UpdateIssueRequestValidator>();
        services.AddScoped<IValidator<ChangeIssueStatusRequest>, ChangeIssueStatusRequestValidator>();
        services.AddScoped<IValidator<ChangeIssuePriorityRequest>, ChangeIssuePriorityRequestValidator>();
        services.AddScoped<IValidator<CreateIssueCommentRequest>, CreateIssueCommentRequestValidator>();
        services.AddScoped<IValidator<UpdateIssueCommentRequest>, UpdateIssueCommentRequestValidator>();

        return services;
    }

    private static IServiceCollection AddNotificationFeature(this IServiceCollection services)
    {
        services.AddScoped<IApplicationEventPublisher, ApplicationEventPublisher>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<INotificationEmailSender, MockNotificationEmailSender>();
        services.AddScoped<IApplicationEventHandler<IssueAssignedEvent>, IssueNotificationHandler>();
        services.AddScoped<IApplicationEventHandler<IssueStatusChangedEvent>, IssueNotificationHandler>();
        services.AddScoped<IApplicationEventHandler<IssueCommentAddedEvent>, IssueNotificationHandler>();

        return services;
    }

    private static IServiceCollection AddSystemJobs(this IServiceCollection services)
    {
        services.AddScoped<IRefreshTokenCleanupJob, RefreshTokenCleanupJob>();
        services.AddScoped<INotificationDispatchJob, NotificationDispatchJob>();
        services.AddScoped<IDueDateReminderJob, DueDateReminderJob>();

        return services;
    }
}
