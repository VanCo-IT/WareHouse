using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class WarehouseEmployeeConfiguration : IEntityTypeConfiguration<WarehouseEmployee>
{
    public void Configure(EntityTypeBuilder<WarehouseEmployee> builder)
    {
        builder.ToTable("WarehouseEmployees", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint("CK_WarehouseEmployees_Dates", "(([AssignedTo] IS NULL OR [AssignedTo]>=[AssignedFrom]))");
            tableBuilder.HasCheckConstraint(
                "CK_WarehouseEmployees_Role",
                "(([AssignmentRole]='Manager' OR [AssignmentRole]='Staff' OR [AssignmentRole]='QualityControl'))");
        });
        builder.HasKey(x => x.WarehouseEmployeeId);

        builder.Property(x => x.WarehouseEmployeeId)
            .HasColumnName("WarehouseEmployeeId")
            .HasColumnType("bigint")
            .IsRequired(true);
        builder.Property(x => x.WarehouseEmployeeId).UseIdentityColumn();
        builder.Property(x => x.WarehouseId)
            .HasColumnName("WarehouseId")
            .HasColumnType("int")
            .IsRequired(true);
        builder.Property(x => x.EmployeeId)
            .HasColumnName("EmployeeId")
            .HasColumnType("int")
            .IsRequired(true);
        builder.Property(x => x.AssignmentRole)
            .HasColumnName("AssignmentRole")
            .HasColumnType("varchar(30)")
            .HasMaxLength(30)
            .IsUnicode(false)
            .HasDefaultValue(WarehouseAssignmentRoles.Staff)
            .IsRequired(true);
        builder.Property(x => x.AssignedFrom)
            .HasColumnName("AssignedFrom")
            .HasColumnType("date")
            .IsRequired(true);
        builder.Property(x => x.AssignedTo)
            .HasColumnName("AssignedTo")
            .HasColumnType("date")
            .IsRequired(false);

        builder.HasOne<Warehouse>()
            .WithMany()
            .HasForeignKey(x => x.WarehouseId)
            .HasConstraintName("FK_WarehouseEmployees_Warehouses")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(x => x.EmployeeId)
            .HasConstraintName("FK_WarehouseEmployees_Employees")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(x => new { x.WarehouseId, x.EmployeeId, x.AssignedFrom }).IsUnique();
        builder.HasIndex(x => new { x.WarehouseId, x.EmployeeId })
            .IsUnique()
            .HasFilter("[AssignedTo] IS NULL")
            .HasDatabaseName("UX_WarehouseEmployees_ActiveEmployee");
        builder.HasIndex(x => x.WarehouseId)
            .IsUnique()
            .HasFilter("[AssignmentRole] = 'Manager' AND [AssignedTo] IS NULL")
            .HasDatabaseName("UX_WarehouseEmployees_ActiveManager");
    }
}
