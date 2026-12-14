using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SocialOps.Api.Features.Conversations.Domain;

namespace SocialOps.Api.Features.Conversations.Infrastructure;

public sealed class ConversationAuditEventConfiguration : IEntityTypeConfiguration<ConversationAuditEvent>
{
    public void Configure(EntityTypeBuilder<ConversationAuditEvent> builder)
    {
        builder.ToTable("conversation_audit_events");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EventType).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Summary).HasMaxLength(500).IsRequired();
        builder.HasIndex(x => new { x.OrganizationId, x.ConversationId, x.CreatedAt });
        builder.HasOne(x => x.Organization).WithMany().HasForeignKey(x => x.OrganizationId);
        builder.HasOne(x => x.Conversation).WithMany().HasForeignKey(x => x.ConversationId);
        builder.HasOne(x => x.Actor).WithMany().HasForeignKey(x => x.ActorUserId);
    }
}
