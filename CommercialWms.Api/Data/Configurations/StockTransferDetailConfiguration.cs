using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class StockTransferDetailConfiguration : IEntityTypeConfiguration<StockTransferDetail>
{
    public void Configure(EntityTypeBuilder<StockTransferDetail> builder)
    {
        builder.ToTable("StockTransferDetails", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint("CK_StockTransferDetails_Received", "(([ReceivedQuantity]<=[RequestedQuantity]))");
            tableBuilder.HasCheckConstraint(
                "CK_StockTransferDetails_Shipped",
                "([ShippedQuantity] IS NULL OR ([ShippedQuantity] >= 0 AND [ShippedQuantity] <= [RequestedQuantity]))");
            tableBuilder.HasCheckConstraint(
                "CK_StockTransferDetails_ReceivedWithinShipped",
                "([ShippedQuantity] IS NULL OR [ReceivedQuantity] <= [ShippedQuantity])");
            tableBuilder.HasCheckConstraint(
                "CK_StockTransferDetails_QcWithinReceived",
                "(([QcAcceptedQuantity] IS NULL AND [QcRejectedQuantity] IS NULL) OR ([QcAcceptedQuantity] IS NOT NULL AND [QcRejectedQuantity] IS NOT NULL AND [QcAcceptedQuantity] >= 0 AND [QcRejectedQuantity] >= 0 AND [QcAcceptedQuantity] + [QcRejectedQuantity] <= [ReceivedQuantity]))");
            tableBuilder.HasCheckConstraint(
                "CK_StockTransferDetails_Lineage",
                "(([LineageKind]='Legacy' AND [WmsRequestId] IS NULL AND [WmsRequestIdKey]=0 AND [WmsRequestLineId] IS NULL AND [UnitId] IS NULL) OR ([LineageKind]='Request' AND [WmsRequestId] IS NOT NULL AND [WmsRequestIdKey]=[WmsRequestId] AND [WmsRequestLineId] IS NOT NULL AND [UnitId] IS NOT NULL))");
        });
        builder.HasKey(x => x.TransferDetailId);

        builder.Property(x => x.TransferDetailId)
            .HasColumnName("TransferDetailId")
            .HasColumnType("bigint")
            .IsRequired(true);
        builder.Property(x => x.TransferDetailId).UseIdentityColumn();
        builder.Property(x => x.TransferId)
            .HasColumnName("TransferId")
            .HasColumnType("bigint")
            .IsRequired(true);
        builder.Property(x => x.WmsRequestId).HasColumnType("bigint");
        builder.Property(x => x.WmsRequestIdKey).HasColumnType("bigint").HasDefaultValue(0L).IsRequired();
        builder.Property(x => x.WmsRequestLineId).HasColumnType("bigint");
        builder.Property(x => x.UnitId).HasColumnType("int");
        builder.Property(x => x.LineageKind)
            .HasColumnType("varchar(16)")
            .HasMaxLength(16)
            .IsUnicode(false)
            .HasDefaultValue(StockTransferLineageKinds.Request)
            .IsRequired();
        builder.Property(x => x.ProductId)
            .HasColumnName("ProductId")
            .HasColumnType("int")
            .IsRequired(true);
        builder.Property(x => x.LotId)
            .HasColumnName("LotId")
            .HasColumnType("bigint")
            .IsRequired(true);
        builder.Property(x => x.SourceBinId)
            .HasColumnName("SourceBinId")
            .HasColumnType("int")
            .IsRequired(true);
        builder.Property(x => x.DestinationBinId)
            .HasColumnName("DestinationBinId")
            .HasColumnType("int")
            .IsRequired(true);
        builder.Property(x => x.RequestedQuantity)
            .HasColumnName("RequestedQuantity")
            .HasColumnType("decimal(18,3)")
            .HasPrecision(18, 3)
            .IsRequired(true);
        builder.Property(x => x.ReceivedQuantity)
            .HasColumnName("ReceivedQuantity")
            .HasColumnType("decimal(18,3)")
            .HasPrecision(18, 3)
            .HasDefaultValueSql("((0))")
            .IsRequired(true);
        builder.Property(x => x.ShippedQuantity)
            .HasColumnType("decimal(18,3)")
            .HasPrecision(18, 3)
            .IsRequired(false);
        builder.Property(x => x.QcAcceptedQuantity)
            .HasColumnType("decimal(18,3)")
            .HasPrecision(18, 3)
            .IsRequired(false);
        builder.Property(x => x.QcRejectedQuantity)
            .HasColumnType("decimal(18,3)")
            .HasPrecision(18, 3)
            .IsRequired(false);

        builder.HasIndex(x => new { x.TransferId, x.WmsRequestLineId })
            .HasDatabaseName("IX_StockTransferDetails_TransferId_WmsRequestLineId")
            .HasFilter("[WmsRequestLineId] IS NOT NULL");

        builder.HasOne<WarehouseBin>()
            .WithMany()
            .HasForeignKey(x => x.DestinationBinId)
            .HasConstraintName("FK_StockTransferDetails_DestinationBins")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Unit>()
            .WithMany()
            .HasForeignKey(x => x.UnitId)
            .HasConstraintName("FK_StockTransferDetails_Units")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<WmsRequestLine>()
            .WithMany()
            .HasForeignKey(x => new { x.WmsRequestId, x.WmsRequestLineId, x.ProductId, x.UnitId })
            .HasPrincipalKey(x => new { x.RequestId, x.RequestLineId, x.ProductId, x.UnitId })
            .HasConstraintName("FK_StockTransferDetails_WmsRequestLines")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<InventoryLot>()
            .WithMany()
            .HasForeignKey(x => x.LotId)
            .HasConstraintName("FK_StockTransferDetails_Lots")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(x => x.ProductId)
            .HasConstraintName("FK_StockTransferDetails_Products")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<WarehouseBin>()
            .WithMany()
            .HasForeignKey(x => x.SourceBinId)
            .HasConstraintName("FK_StockTransferDetails_SourceBins")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<StockTransfer>()
            .WithMany()
            .HasForeignKey(x => new { x.TransferId, x.WmsRequestIdKey, x.LineageKind })
            .HasPrincipalKey(x => new { x.TransferId, x.WmsRequestIdKey, x.LineageKind })
            .HasConstraintName("FK_StockTransferDetails_Transfers")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
