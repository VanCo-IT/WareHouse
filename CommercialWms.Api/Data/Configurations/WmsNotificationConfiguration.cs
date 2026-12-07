using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class WmsNotificationConfiguration : IEntityTypeConfiguration<WmsNotification>
{
    public void Configure(EntityTypeBuilder<WmsNotification> builder)
    {
        builder.ToTable("WmsNotifications");
        builder.HasKey(item => item.NotificationId);
        builder.Property(item => item.NotificationId).UseIdentityColumn();
        builder.Property(item => item.UserId).HasColumnType("int").IsRequired();
        builder.Property(item => item.RequestId).HasColumnType("bigint");
        builder.Property(item => item.Title).HasColumnType("nvarchar(160)").HasMaxLength(160).IsRequired();
        builder.Property(item => item.Message).HasColumnType("nvarchar(500)").HasMaxLength(500).IsRequired();
        builder.Property(item => item.Link).HasColumnType("varchar(300)").HasMaxLength(300).IsUnicode(false).IsRequired();
        builder.Property(item => item.CreatedAt).HasColumnType("datetime2(7)").HasDefaultValueSql("(sysutcdatetime())");
        builder.Property(item => item.ReadAt).HasColumnType("datetime2(7)");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WmsRequest>().WithMany().HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(item => new { item.UserId, item.ReadAt, item.CreatedAt });
    }
}
