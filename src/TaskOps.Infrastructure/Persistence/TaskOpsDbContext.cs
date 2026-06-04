using Microsoft.EntityFrameworkCore;
using TaskOps.Domain.Modules.Identity;
using TaskOps.Domain.Modules.Issues;
using TaskOps.Domain.Modules.Notifications;
using TaskOps.Domain.Modules.Organizations;
using TaskOps.Domain.Modules.Projects;
using TaskOps.Domain.SharedKernel;

namespace TaskOps.Infrastructure.Persistence;

public sealed class TaskOpsDbContext(
    DbContextOptions<TaskOpsDbContext> options,
    TimeProvider timeProvider) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<Issue> Issues => Set<Issue>();

    public DbSet<IssueComment> IssueComments => Set<IssueComment>();

    public DbSet<IssueActivity> IssueActivities => Set<IssueActivity>();

    public DbSet<IssueWatch> IssueWatches => Set<IssueWatch>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public override int SaveChanges()
    {
        ApplyAuditFields();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyAuditFields();
        return base.SaveChangesAsync(cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TaskOpsDbContext).Assembly);
    }

    private void ApplyAuditFields()
    {
        var utcNow = timeProvider.GetUtcNow();

        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = utcNow;
                entry.Entity.UpdatedAt = utcNow;
            }

            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = utcNow;
            }
        }
    }
}
