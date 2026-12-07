using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class DeliveryQualityInspectionConfiguration : IEntityTypeConfiguration<DeliveryQualityInspection>
{
    public void Configure(EntityTypeBuilder<DeliveryQualityInspection> builder)
    {
        builder.ToTable("DeliveryQualityInspections", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_DeliveryQualityInspections_Result",
                "(([Result]='Conditional' OR [Result]='Failed' OR [Result]='Passed' OR [Result]='Pending'))");
        });
        builder.HasKey(item => item.DeliveryQualityInspectionId);

        builder.Property(item => item.DeliveryQualityInspectionId)
            .HasColumnName("DeliveryQualityInspectionId")
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(item => item.InspectionNumber)
            .HasColumnName("InspectionNumber")
            .HasColumnType("varchar(40)")
            .HasMaxLength(40)
            .IsUnicode(false)
            .IsRequired();
        builder.Property(item => item.DeliveryId)
            .HasColumnName("DeliveryId")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(item => item.InspectedAt)
            .HasColumnName("InspectedAt")
            .HasColumnType("datetime2(7)")
            .HasDefaultValueSql("(sysutcdatetime())")
            .IsRequired();
        builder.Property(item => item.InspectorEmployeeId)
            .HasColumnName("InspectorEmployeeId")
            .HasColumnType("int");
        builder.Property(item => item.Result)
            .HasColumnName("Result")
            .HasColumnType("varchar(20)")
            .HasMaxLength(20)
            .IsUnicode(false)
            .HasDefaultValueSql("('Pending')")
            .IsRequired();
        builder.Property(item => item.Note)
            .HasColumnName("Note")
            .HasColumnType("nvarchar(500)")
            .HasMaxLength(500)
            .IsUnicode()
            .IsRequired(false);

        builder.HasOne<Delivery>()
            .WithMany()
            .HasForeignKey(item => item.DeliveryId)
            .HasConstraintName("FK_DeliveryQualityInspections_Deliveries")
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(item => item.InspectorEmployeeId)
            .HasConstraintName("FK_DeliveryQualityInspections_Employees")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(item => item.InspectionNumber).IsUnique();
        builder.HasIndex(item => new { item.DeliveryId, item.InspectedAt })
            .HasDatabaseName("IX_DeliveryQualityInspections_Delivery_InspectedAt");
    }
}
