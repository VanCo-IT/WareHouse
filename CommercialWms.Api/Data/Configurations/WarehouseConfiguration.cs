using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable("Warehouses", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_Warehouses_Type",
                "(([WarehouseType]='Unclassified' OR [WarehouseType]='Central' OR [WarehouseType]='Branch'))");
            tableBuilder.HasCheckConstraint(
                "CK_Warehouses_ParentType",
                "(([WarehouseType]<>'Central' OR [ParentWarehouseId] IS NULL) AND ([WarehouseType]<>'Branch' OR [ParentWarehouseId] IS NOT NULL))");
        });
        builder.HasKey(x => x.WarehouseId);

        builder.Property(x => x.WarehouseId)
            .HasColumnName("WarehouseId")
            .HasColumnType("int")
            .IsRequired(true);
        builder.Property(x => x.WarehouseId).UseIdentityColumn();
        builder.Property(x => x.ParentWarehouseId)
            .HasColumnName("ParentWarehouseId")
            .HasColumnType("int")
            .IsRequired(false);
        builder.Property(x => x.WarehouseType)
            .HasColumnName("WarehouseType")
            .HasColumnType("varchar(20)")
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValue(WarehouseTypes.Unclassified)
            .IsRequired(true);
        builder.Property(x => x.WarehouseCode)
            .HasColumnName("WarehouseCode")
            .HasColumnType("varchar(30)")
            .HasMaxLength(30)
            .IsUnicode(false)
            .IsRequired(true);
        builder.Property(x => x.WarehouseName)
            .HasColumnName("WarehouseName")
            .HasColumnType("nvarchar(150)")
            .HasMaxLength(150)
            .IsUnicode(true)
            .IsRequired(true);
        builder.Property(x => x.Address)
            .HasColumnName("Address")
            .HasColumnType("nvarchar(300)")
            .HasMaxLength(300)
            .IsUnicode(true)
            .IsRequired(true);
        builder.Property(x => x.IsActive)
            .HasColumnName("IsActive")
            .HasColumnType("bit")
            .HasDefaultValueSql("((1))")
            .HasSentinel(true)
            .IsRequired(true);


        builder.HasIndex(x => x.WarehouseCode).IsUnique();
        builder.HasIndex(x => x.WarehouseType)
            .IsUnique()
            .HasFilter("[WarehouseType] = 'Central'")
            .HasDatabaseName("UX_Warehouses_OneCentral");

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.ParentWarehouseId)
            .HasConstraintName("FK_Warehouses_Parent")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
