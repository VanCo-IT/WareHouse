using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class ExternalDispatchConfiguration : IEntityTypeConfiguration<ExternalDispatch>
{
    public void Configure(EntityTypeBuilder<ExternalDispatch> builder)
    {
        builder.ToTable("ExternalDispatches", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_ExternalDispatches_Status",
                "(([Status]='Cancelled' OR [Status]='Delivered' OR [Status]='Shipped' OR [Status]='Picking' OR [Status]='Approved' OR [Status]='Draft'))");
        });
        builder.HasKey(item => item.ExternalDispatchId);
        builder.Property(item => item.ExternalDispatchId).HasColumnType("bigint").UseIdentityColumn();
        builder.Property(item => item.DispatchNumber)
            .HasColumnType("varchar(40)").HasMaxLength(40).IsUnicode(false).IsRequired();
        builder.Property(item => item.WarehouseId).HasColumnType("int").IsRequired();
        builder.Property(item => item.RecipientName)
            .HasColumnType("nvarchar(120)").HasMaxLength(120).IsUnicode().IsRequired();
        builder.Property(item => item.RecipientAddress)
            .HasColumnType("nvarchar(300)").HasMaxLength(300).IsUnicode().IsRequired();
        builder.Property(item => item.Reason)
            .HasColumnType("nvarchar(500)").HasMaxLength(500).IsUnicode().IsRequired();
        builder.Property(item => item.Status)
            .HasColumnType("varchar(20)").HasMaxLength(20).IsUnicode(false).HasDefaultValueSql("('Draft')");
        builder.Property(item => item.CreatedAt)
            .HasColumnType("datetime2(7)").HasDefaultValueSql("(sysutcdatetime())");
        builder.Property(item => item.CreatedByEmployeeId).HasColumnType("int");
        builder.Property(item => item.ApprovedAt).HasColumnType("datetime2(7)");
        builder.Property(item => item.ApprovedByEmployeeId).HasColumnType("int");
        builder.Property(item => item.ShippedAt).HasColumnType("datetime2(7)");
        builder.Property(item => item.ShippedByEmployeeId).HasColumnType("int");
        builder.Property(item => item.DeliveredAt).HasColumnType("datetime2(7)");
        builder.Property(item => item.DeliveredByEmployeeId).HasColumnType("int");

        builder.HasOne<Warehouse>().WithMany().HasForeignKey(item => item.WarehouseId)
            .HasConstraintName("FK_ExternalDispatches_Warehouses").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>().WithMany().HasForeignKey(item => item.CreatedByEmployeeId)
            .HasConstraintName("FK_ExternalDispatches_CreatedByEmployees").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>().WithMany().HasForeignKey(item => item.ApprovedByEmployeeId)
            .HasConstraintName("FK_ExternalDispatches_ApprovedByEmployees").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>().WithMany().HasForeignKey(item => item.ShippedByEmployeeId)
            .HasConstraintName("FK_ExternalDispatches_ShippedByEmployees").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>().WithMany().HasForeignKey(item => item.DeliveredByEmployeeId)
            .HasConstraintName("FK_ExternalDispatches_DeliveredByEmployees").OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(item => item.DispatchNumber).IsUnique();
        builder.HasIndex(item => new { item.WarehouseId, item.Status, item.CreatedAt })
            .HasDatabaseName("IX_ExternalDispatches_Warehouse_Status_CreatedAt");
    }
}
