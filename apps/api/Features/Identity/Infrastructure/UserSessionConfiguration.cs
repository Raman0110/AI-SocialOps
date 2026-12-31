using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SocialOps.Api.Features.Identity.Domain;

namespace SocialOps.Api.Features.Identity.Infrastructure;

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("user_sessions");

        // Two simultaneous refreshes must not both rotate the token.
        builder.Property(x => x.TokenHash).HasMaxLength(64).IsRequired().IsConcurrencyToken();
        builder.Property(x => x.PreviousTokenHash).HasMaxLength(64);
        builder.Property(x => x.RevokedReason).HasMaxLength(50);
        builder.Property(x => x.IpAddress).HasMaxLength(45);
        builder.Property(x => x.UserAgent).HasMaxLength(300);

        builder.HasIndex(x => x.UserId);
        builder.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);
    }
}
