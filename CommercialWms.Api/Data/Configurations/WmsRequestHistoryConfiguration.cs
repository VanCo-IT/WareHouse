using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class WmsRequestHistoryConfiguration : IEntityTypeConfiguration<WmsRequestHistory>
{
    public void Configure(EntityTypeBuilder<WmsRequestHistory> builder)
    {
        builder.ToTable("WmsRequestHistory", table =>
            table.HasCheckConstraint(
                "CK_WmsRequestHistory_OperationPair",
                "(([OperationId] IS NULL AND [OperationPayloadHash] IS NULL) OR ([OperationId] IS NOT NULL AND [OperationPayloadHash] IS NOT NULL))"));
        builder.HasKey(item => item.RequestHistoryId);
        builder.Property(item => item.RequestHistoryId).UseIdentityColumn();
        builder.Property(item => item.RequestId).HasColumnType("bigint").IsRequired();
        builder.Property(item => item.UserId).HasColumnType("int");
        builder.Property(item => item.ActionName).HasColumnType("varchar(30)").HasMaxLength(30).IsUnicode(false).IsRequired();
        builder.Property(item => item.FromStatus).HasColumnType("varchar(20)").HasMaxLength(20).IsUnicode(false);
        builder.Property(item => item.ToStatus).HasColumnType("varchar(20)").HasMaxLength(20).IsUnicode(false);
        builder.Property(item => item.Comment).HasColumnType("nvarchar(500)").HasMaxLength(500);
        builder.Property(item => item.WarehouseId).HasColumnType("int");
        builder.Property(item => item.SourceAssignmentVersion).HasColumnType("int");
        builder.Property(item => item.OperationId).HasColumnType("uniqueidentifier");
        builder.Property(item => item.OperationPayloadHash).HasColumnType("varchar(64)").HasMaxLength(64).IsUnicode(false);
        builder.Property(item => item.CreatedAt).HasColumnType("datetime2(7)").HasDefaultValueSql("(sysutcdatetime())");
        builder.HasOne(item => item.Request).WithMany().HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(item => item.WarehouseId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(item => new { item.RequestId, item.CreatedAt });
        builder.HasIndex(item => new { item.RequestId, item.SourceAssignmentVersion })
            .IsUnique()
            .HasFilter("[ActionName] IN ('SourceAccepted','SourceRejected') AND [SourceAssignmentVersion] IS NOT NULL");
        builder.HasIndex(item => new { item.RequestId, item.OperationId })
            .IsUnique()
            .HasFilter("[OperationId] IS NOT NULL");
    }
}
