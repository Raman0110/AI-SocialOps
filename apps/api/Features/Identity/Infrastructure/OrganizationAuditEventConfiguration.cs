using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SocialOps.Api.Features.Identity.Domain;

namespace SocialOps.Api.Features.Identity.Infrastructure;

public sealed class OrganizationAuditEventConfiguration : IEntityTypeConfiguration<OrganizationAuditEvent>
{
    public void Configure(EntityTypeBuilder<OrganizationAuditEvent> builder)
    {
        builder.ToTable("organization_audit_events");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EventType).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Summary).HasMaxLength(500).IsRequired();
        builder.HasIndex(x => new { x.OrganizationId, x.CreatedAt });
        builder.HasOne(x => x.Organization).WithMany().HasForeignKey(x => x.OrganizationId);
        builder.HasOne(x => x.Actor).WithMany().HasForeignKey(x => x.ActorUserId);
    }
}
