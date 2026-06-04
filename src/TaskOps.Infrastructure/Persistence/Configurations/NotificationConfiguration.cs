using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskOps.Domain.Modules.Notifications;

namespace TaskOps.Infrastructure.Persistence.Configurations;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> entity)
    {
        entity.HasKey(notification => notification.Id);
        entity.Property(notification => notification.Type).HasConversion<string>().HasMaxLength(80).IsRequired();
        entity.Property(notification => notification.Title).HasMaxLength(160).IsRequired();
        entity.Property(notification => notification.Body).HasMaxLength(1000).IsRequired();
        entity.Property(notification => notification.CreatedAt).IsRequired();

        entity.HasIndex(notification => new { notification.RecipientUserId, notification.ReadAt, notification.CreatedAt });
        entity.HasIndex(notification => new { notification.EmailDispatchedAt, notification.CreatedAt });
        entity.HasIndex(notification => new { notification.OrganizationId, notification.CreatedAt });
        entity.HasIndex(notification => new { notification.RecipientUserId, notification.Type, notification.SourceId }).IsUnique();

        entity.HasOne(notification => notification.RecipientUser)
            .WithMany()
            .HasForeignKey(notification => notification.RecipientUserId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(notification => notification.Organization)
            .WithMany()
            .HasForeignKey(notification => notification.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(notification => notification.Project)
            .WithMany()
            .HasForeignKey(notification => new { notification.ProjectId, notification.OrganizationId })
            .HasPrincipalKey(project => new { project.Id, project.OrganizationId })
            .OnDelete(DeleteBehavior.NoAction);

        entity.HasOne(notification => notification.Issue)
            .WithMany()
            .HasForeignKey(notification => new { notification.IssueId, notification.OrganizationId })
            .HasPrincipalKey(issue => new { issue.Id, issue.OrganizationId })
            .OnDelete(DeleteBehavior.NoAction);
    }
}
