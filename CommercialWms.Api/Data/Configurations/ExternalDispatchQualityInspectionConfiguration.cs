using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class ExternalDispatchQualityInspectionConfiguration : IEntityTypeConfiguration<ExternalDispatchQualityInspection>
{
    public void Configure(EntityTypeBuilder<ExternalDispatchQualityInspection> builder)
    {
        builder.ToTable("ExternalDispatchQualityInspections", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_ExternalDispatchQualityInspections_Result",
                "(([Result]='Conditional' OR [Result]='Failed' OR [Result]='Passed' OR [Result]='Pending'))");
        });
        builder.HasKey(item => item.ExternalDispatchQualityInspectionId);
        builder.Property(item => item.ExternalDispatchQualityInspectionId).HasColumnType("bigint").UseIdentityColumn();
        builder.Property(item => item.InspectionNumber)
            .HasColumnType("varchar(40)").HasMaxLength(40).IsUnicode(false).IsRequired();
        builder.Property(item => item.ExternalDispatchId).HasColumnType("bigint").IsRequired();
        builder.Property(item => item.InspectedAt)
            .HasColumnType("datetime2(7)").HasDefaultValueSql("(sysutcdatetime())").IsRequired();
        builder.Property(item => item.InspectorEmployeeId).HasColumnType("int");
        builder.Property(item => item.Result)
            .HasColumnType("varchar(20)").HasMaxLength(20).IsUnicode(false).HasDefaultValueSql("('Pending')");
        builder.Property(item => item.Note).HasColumnType("nvarchar(500)").HasMaxLength(500).IsUnicode();

        builder.HasOne<ExternalDispatch>().WithMany().HasForeignKey(item => item.ExternalDispatchId)
            .HasConstraintName("FK_ExternalDispatchQualityInspections_ExternalDispatches").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Employee>().WithMany().HasForeignKey(item => item.InspectorEmployeeId)
            .HasConstraintName("FK_ExternalDispatchQualityInspections_Employees").OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(item => item.InspectionNumber).IsUnique();
        builder.HasIndex(item => new { item.ExternalDispatchId, item.InspectedAt });
    }
}
