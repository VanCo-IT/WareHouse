using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class ExternalDispatchQualityInspectionDetailConfiguration : IEntityTypeConfiguration<ExternalDispatchQualityInspectionDetail>
{
    public void Configure(EntityTypeBuilder<ExternalDispatchQualityInspectionDetail> builder)
    {
        builder.ToTable("ExternalDispatchQualityInspectionDetails", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_ExternalDispatchQualityInspectionDetails_Result",
                "(([Result]='NotApplicable' OR [Result]='Pending' OR [Result]='Fail' OR [Result]='Pass'))");
            tableBuilder.HasCheckConstraint(
                "CK_ExternalDispatchQualityInspectionDetails_QcPassedQuantity",
                "([QcPassedQuantity] IS NULL OR ([QcPassedQuantity] >= 0 AND (([Result] = 'Pass' AND [QcPassedQuantity] > 0) OR ([Result] <> 'Pass' AND [QcPassedQuantity] = 0))))");
        });
        builder.HasKey(item => item.ExternalDispatchQualityInspectionDetailId);
        builder.Property(item => item.ExternalDispatchQualityInspectionDetailId).HasColumnType("bigint").UseIdentityColumn();
        builder.Property(item => item.ExternalDispatchQualityInspectionId).HasColumnType("bigint").IsRequired();
        builder.Property(item => item.ExternalDispatchDetailId).HasColumnType("bigint").IsRequired();
        builder.Property(item => item.CheckName)
            .HasColumnType("nvarchar(120)").HasMaxLength(120).IsUnicode().IsRequired();
        builder.Property(item => item.Result).HasColumnType("varchar(20)").HasMaxLength(20).IsUnicode(false).IsRequired();
        builder.Property(item => item.QcPassedQuantity).HasColumnType("decimal(18,3)").HasPrecision(18, 3);
        builder.Property(item => item.Note).HasColumnType("nvarchar(300)").HasMaxLength(300).IsUnicode();

        builder.HasOne<ExternalDispatchQualityInspection>().WithMany()
            .HasForeignKey(item => item.ExternalDispatchQualityInspectionId)
            .HasConstraintName("FK_ExternalDispatchQualityInspectionDetails_Inspections")
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ExternalDispatchDetail>().WithMany()
            .HasForeignKey(item => item.ExternalDispatchDetailId)
            .HasConstraintName("FK_ExternalDispatchQualityInspectionDetails_DispatchDetails")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(item => new
        {
            item.ExternalDispatchQualityInspectionId,
            item.ExternalDispatchDetailId,
            item.CheckName
        }).IsUnique();
    }
}
