using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class WmsRequestConfiguration : IEntityTypeConfiguration<WmsRequest>
{
    public void Configure(EntityTypeBuilder<WmsRequest> builder)
    {
        builder.ToTable("WmsRequests", table =>
        {
            table.HasCheckConstraint(
                "CK_WmsRequests_RequestType",
                "([RequestType] IN ('Inbound','Outbound','Transfer','StockCount','Disposal','Discrepancy'))");
            table.HasCheckConstraint(
                "CK_WmsRequests_Status",
                "([Status] IN ('Draft','Pending','Approved','Rejected','InProgress','PartiallyFulfilled','Shipped','PartiallyReceived','Completed','Cancelled'))");
            table.HasCheckConstraint(
                "CK_WmsRequests_OriginalRequestKey",
                "(([OriginalRequestId] IS NULL AND [OriginalRequestIdKey]=0) OR ([OriginalRequestId] IS NOT NULL AND [OriginalRequestIdKey]=[OriginalRequestId]))");
        });
        builder.HasKey(item => item.RequestId);
        builder.HasAlternateKey(item => new { item.RequestId, item.OriginalRequestIdKey });
        builder.Property(item => item.RequestId).UseIdentityColumn();
        builder.Property(item => item.RequestNumber).HasColumnType("varchar(32)").HasMaxLength(32).IsUnicode(false).IsRequired();
        builder.Property(item => item.RequestType).HasColumnType("varchar(20)").HasMaxLength(20).IsUnicode(false).IsRequired();
        builder.Property(item => item.Status).HasColumnType("varchar(20)").HasMaxLength(20).IsUnicode(false).IsRequired();
        builder.Property(item => item.RequesterUserId).HasColumnType("int").IsRequired();
        builder.Property(item => item.RequesterEmployeeId).HasColumnType("int");
        builder.Property(item => item.RequesterWarehouseId).HasColumnType("int");
        builder.Property(item => item.SourceWarehouseId).HasColumnType("int");
        builder.Property(item => item.DestinationWarehouseId).HasColumnType("int");
        builder.Property(item => item.OriginalRequestId).HasColumnType("bigint");
        builder.Property(item => item.OriginalRequestIdKey).HasColumnType("bigint").HasDefaultValue(0L).IsRequired();
        builder.Property(item => item.SourceAssignmentVersion)
            .HasColumnType("int")
            .HasDefaultValue(0)
            .IsConcurrencyToken()
            .IsRequired();
        builder.Property(item => item.Reason).HasColumnType("nvarchar(500)").HasMaxLength(500).IsRequired();
        builder.Property(item => item.AssignedToUserId).HasColumnType("int");
        builder.Property(item => item.ApprovedByUserId).HasColumnType("int");
        builder.Property(item => item.ApprovedAt).HasColumnType("datetime2(7)");
        builder.Property(item => item.RejectedByUserId).HasColumnType("int");
        builder.Property(item => item.RejectedAt).HasColumnType("datetime2(7)");
        builder.Property(item => item.CompletedAt).HasColumnType("datetime2(7)");
        builder.Property(item => item.CreatedAt).HasColumnType("datetime2(7)").HasDefaultValueSql("(sysutcdatetime())");
        builder.Property(item => item.UpdatedAt).HasColumnType("datetime2(7)").HasDefaultValueSql("(sysutcdatetime())");

        builder.HasIndex(item => item.RequestNumber).IsUnique();
        builder.HasIndex(item => new { item.Status, item.CreatedAt });
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.RequesterUserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.AssignedToUserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ApprovedByUserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.RejectedByUserId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>().WithMany().HasForeignKey(item => item.RequesterEmployeeId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(item => item.RequesterWarehouseId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(item => item.SourceWarehouseId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(item => item.DestinationWarehouseId).OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<WmsRequest>().WithMany().HasForeignKey(item => item.OriginalRequestId).OnDelete(DeleteBehavior.NoAction);
    }
}
