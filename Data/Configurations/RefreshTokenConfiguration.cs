using Auth_web_api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Auth_web_api.Data.Configurations
{
    public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
    {
        public void Configure(EntityTypeBuilder<RefreshToken> builder)
        {
            builder.ToTable("RefreshTokens");

            builder.HasKey(rt => rt.Id);

            builder.Property(rt => rt.Id)
                .ValueGeneratedNever();

            builder.Property(rt => rt.TokenHash)
                .IsRequired()
                .HasMaxLength(512);

            builder.HasIndex(rt => rt.TokenHash)
                .IsUnique();

            builder.HasIndex(rt => rt.UserId);

            builder.Property(rt => rt.CreatedAt)
                .IsRequired()
                .HasColumnType("timestamptz");

            builder.Property(rt => rt.ExpiresAt)
                .IsRequired()
                .HasColumnType("timestamptz");

            builder.Property(rt => rt.RevokedAt)
                .HasColumnType("timestamptz");

            builder.HasOne(rt => rt.User)
                .WithMany(u => u.RefreshTokens)
                .HasForeignKey(rt => rt.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
