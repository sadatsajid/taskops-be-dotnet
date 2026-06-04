using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskOps.Domain.Modules.Issues;

namespace TaskOps.Infrastructure.Persistence.Configurations;

public sealed class IssueWatchConfiguration : IEntityTypeConfiguration<IssueWatch>
{
    public void Configure(EntityTypeBuilder<IssueWatch> entity)
    {
        entity.HasKey(watch => watch.Id);
        entity.Property(watch => watch.CreatedAt).IsRequired();

        entity.HasIndex(watch => new { watch.OrganizationId, watch.IssueId, watch.WatcherMemberId }).IsUnique();
        entity.HasIndex(watch => watch.WatcherMemberId);

        entity.HasOne(watch => watch.Issue)
            .WithMany(issue => issue.Watches)
            .HasForeignKey(watch => new { watch.IssueId, watch.OrganizationId })
            .HasPrincipalKey(issue => new { issue.Id, issue.OrganizationId })
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(watch => watch.Watcher)
            .WithMany()
            .HasForeignKey(watch => new { watch.WatcherMemberId, watch.OrganizationId })
            .HasPrincipalKey(member => new { member.Id, member.OrganizationId })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
