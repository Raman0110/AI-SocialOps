using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SocialOps.Api.Features.Conversations.Domain;

namespace SocialOps.Api.Features.Conversations.Infrastructure;

public sealed class MessageConfiguration: IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("messages");

        builder.Property(x => x.Direction)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.SenderType)
            .HasConversion<string>()
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.DeliveryStatus)
            .HasConversion<string>()
            .HasMaxLength(50)
            .HasDefaultValue(MessageDeliveryStatus.None)
            .IsRequired();

        builder.Property(x => x.DeliveryError)
            .HasMaxLength(500);

        builder.Property(x => x.DeliveryAttempts)
            .IsConcurrencyToken();

        builder.HasIndex(x => x.NextDeliveryAttemptAt)
            .HasFilter("\"DeliveryStatus\" = 'Pending'");

        builder.Property(x => x.Content)
            .IsRequired();

        builder.Property(x => x.ExternalMessageId)
            .HasMaxLength(200);

        builder.HasIndex(x => new
        {
            x.ConversationId,
            x.SentAt
        });

        builder.HasIndex(x => x.ExternalMessageId)
            .IsUnique()
            .HasFilter("\"ExternalMessageId\" IS NOT NULL");
    }
}
