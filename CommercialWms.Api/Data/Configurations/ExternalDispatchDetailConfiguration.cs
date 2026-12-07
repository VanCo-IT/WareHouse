using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class ExternalDispatchDetailConfiguration : IEntityTypeConfiguration<ExternalDispatchDetail>
{
    public void Configure(EntityTypeBuilder<ExternalDispatchDetail> builder)
    {
        builder.ToTable("ExternalDispatchDetails", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_ExternalDispatchDetails_Quantities",
                "([PlannedQuantity] > 0 AND ([QcPassedQuantity] IS NULL OR ([QcPassedQuantity] >= 0 AND [QcPassedQuantity] <= [PlannedQuantity])) AND ([ActualShippedQuantity] IS NULL OR ([ActualShippedQuantity] >= 0 AND [ActualShippedQuantity] <= [PlannedQuantity] AND ([QcPassedQuantity] IS NULL OR [ActualShippedQuantity] <= [QcPassedQuantity]))))");
        });
        builder.HasKey(item => item.ExternalDispatchDetailId);
        builder.Property(item => item.ExternalDispatchDetailId).HasColumnType("bigint").UseIdentityColumn();
        builder.Property(item => item.ExternalDispatchId).HasColumnType("bigint").IsRequired();
        builder.Property(item => item.ProductId).HasColumnType("int").IsRequired();
        builder.Property(item => item.UnitId).HasColumnType("int").IsRequired();
        builder.Property(item => item.LotId).HasColumnType("bigint").IsRequired();
        builder.Property(item => item.BinId).HasColumnType("int").IsRequired();
        builder.Property(item => item.PlannedQuantity).HasColumnType("decimal(18,3)").HasPrecision(18, 3).IsRequired();
        builder.Property(item => item.QcPassedQuantity).HasColumnType("decimal(18,3)").HasPrecision(18, 3);
        builder.Property(item => item.ActualShippedQuantity).HasColumnType("decimal(18,3)").HasPrecision(18, 3);

        builder.HasOne<ExternalDispatch>().WithMany().HasForeignKey(item => item.ExternalDispatchId)
            .HasConstraintName("FK_ExternalDispatchDetails_ExternalDispatches").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Product>().WithMany().HasForeignKey(item => item.ProductId)
            .HasConstraintName("FK_ExternalDispatchDetails_Products").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Unit>().WithMany().HasForeignKey(item => item.UnitId)
            .HasConstraintName("FK_ExternalDispatchDetails_Units").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<InventoryLot>().WithMany().HasForeignKey(item => item.LotId)
            .HasConstraintName("FK_ExternalDispatchDetails_Lots").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<WarehouseBin>().WithMany().HasForeignKey(item => item.BinId)
            .HasConstraintName("FK_ExternalDispatchDetails_Bins").OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(item => new { item.ExternalDispatchId, item.ProductId, item.LotId, item.BinId });
    }
}
