using Auth_web_api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Auth_web_api.Data.Configurations
{
    public class PermissionConfiguration : IEntityTypeConfiguration<Permission>
    {
        public void Configure(EntityTypeBuilder<Permission> builder)
        {
            builder.ToTable("Permissions");

            builder.HasKey(p => p.Id);

            builder.Property(p => p.Id)
                .UseIdentityByDefaultColumn();

            builder.Property(p => p.Name)
                .IsRequired()
                .HasMaxLength(150);

            builder.HasIndex(p => p.Name)
                .IsUnique();
        }
    }
}
