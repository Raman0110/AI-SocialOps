using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SocialOps.Api.Features.Conversations.Domain;

namespace SocialOps.Api.Features.Conversations.Infrastructure;

public sealed class InternalNoteConfiguration : IEntityTypeConfiguration<InternalNote>
{
    public void Configure(EntityTypeBuilder<InternalNote> builder)
    {
        builder.ToTable("internal_notes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Content).HasMaxLength(5000).IsRequired();
        builder.HasIndex(x => new { x.ConversationId, x.CreatedAt });
        builder.HasOne(x => x.Conversation).WithMany(x => x.InternalNotes).HasForeignKey(x => x.ConversationId);
        builder.HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorUserId);
    }
}
