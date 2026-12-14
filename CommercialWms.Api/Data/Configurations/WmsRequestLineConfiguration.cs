using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class WmsRequestLineConfiguration : IEntityTypeConfiguration<WmsRequestLine>
{
    public void Configure(EntityTypeBuilder<WmsRequestLine> builder)
    {
        builder.ToTable("WmsRequestLines", table =>
        {
            table.HasCheckConstraint("CK_WmsRequestLines_Quantity", "([Quantity] > 0)");
            table.HasCheckConstraint(
                "CK_WmsRequestLines_ApprovedQuantity",
                "([ApprovedQuantity] IS NULL OR ([ApprovedQuantity] > 0 AND [ApprovedQuantity] <= [Quantity]))");
            table.HasCheckConstraint(
                "CK_WmsRequestLines_OriginalLinePair",
                "(([LineageKind]='Legacy' AND [OriginalRequestId] IS NULL AND [OriginalRequestLineId] IS NULL) OR ([LineageKind]='Root' AND [OriginalRequestId] IS NULL AND [OriginalRequestLineId] IS NULL AND [OriginalRequestIdKey]=0) OR ([LineageKind]='Request' AND [OriginalRequestId] IS NOT NULL AND [OriginalRequestLineId] IS NOT NULL AND [OriginalRequestIdKey]=[OriginalRequestId]))");
        });
        builder.HasKey(item => item.RequestLineId);
        builder.Property(item => item.RequestLineId).UseIdentityColumn();
        builder.Property(item => item.RequestId).HasColumnType("bigint").IsRequired();
        builder.Property(item => item.OriginalRequestId).HasColumnType("bigint");
        builder.Property(item => item.OriginalRequestIdKey).HasColumnType("bigint").HasDefaultValue(0L).IsRequired();
        builder.Property(item => item.OriginalRequestLineId).HasColumnType("bigint");
        builder.Property(item => item.LineageKind)
            .HasColumnType("varchar(16)")
            .HasMaxLength(16)
            .IsUnicode(false)
            .HasDefaultValue(WmsRequestLineageKinds.Root)
            .IsRequired();
        builder.Property(item => item.ProductId).HasColumnType("int").IsRequired();
        builder.Property(item => item.UnitId).HasColumnType("int").IsRequired();
        builder.Property(item => item.Quantity).HasColumnType("decimal(18,3)").HasPrecision(18, 3).IsRequired();
        builder.Property(item => item.ApprovedQuantity).HasColumnType("decimal(18,3)").HasPrecision(18, 3);
        builder.Property(item => item.Notes).HasColumnType("nvarchar(250)").HasMaxLength(250);

        builder.HasOne(item => item.Request).WithMany().HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WmsRequest>()
            .WithMany()
            .HasForeignKey(item => new { item.RequestId, item.OriginalRequestIdKey })
            .HasPrincipalKey(item => new { item.RequestId, item.OriginalRequestIdKey })
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne(item => item.OriginalRequestLine)
            .WithMany()
            .HasForeignKey(item => new
            {
                item.OriginalRequestId,
                item.OriginalRequestLineId,
                item.ProductId,
                item.UnitId
            })
            .HasPrincipalKey(item => new
            {
                item.RequestId,
                item.RequestLineId,
                item.ProductId,
                item.UnitId
            })
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Product>().WithMany().HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Unit>().WithMany().HasForeignKey(item => item.UnitId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(item => item.RequestId);
    }
}
