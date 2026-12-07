using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class DeliveryQualityInspectionDetailConfiguration : IEntityTypeConfiguration<DeliveryQualityInspectionDetail>
{
    public void Configure(EntityTypeBuilder<DeliveryQualityInspectionDetail> builder)
    {
        builder.ToTable("DeliveryQualityInspectionDetails", tableBuilder =>
        {
            tableBuilder.HasCheckConstraint(
                "CK_DeliveryQualityInspectionDetails_Result",
                "(([Result]='NotApplicable' OR [Result]='Pending' OR [Result]='Fail' OR [Result]='Pass'))");
        });
        builder.HasKey(item => item.DeliveryQualityInspectionDetailId);

        builder.Property(item => item.DeliveryQualityInspectionDetailId)
            .HasColumnName("DeliveryQualityInspectionDetailId")
            .HasColumnType("bigint")
            .UseIdentityColumn();
        builder.Property(item => item.DeliveryQualityInspectionId)
            .HasColumnName("DeliveryQualityInspectionId")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(item => item.DeliveryDetailId)
            .HasColumnName("DeliveryDetailId")
            .HasColumnType("bigint")
            .IsRequired();
        builder.Property(item => item.CheckName)
            .HasColumnName("CheckName")
            .HasColumnType("nvarchar(120)")
            .HasMaxLength(120)
            .IsUnicode()
            .IsRequired();
        builder.Property(item => item.Result)
            .HasColumnName("Result")
            .HasColumnType("varchar(20)")
            .HasMaxLength(20)
            .IsUnicode(false)
            .IsRequired();
        builder.Property(item => item.Note)
            .HasColumnName("Note")
            .HasColumnType("nvarchar(300)")
            .HasMaxLength(300)
            .IsUnicode()
            .IsRequired(false);

        builder.HasOne<DeliveryQualityInspection>()
            .WithMany()
            .HasForeignKey(item => item.DeliveryQualityInspectionId)
            .HasConstraintName("FK_DeliveryQualityInspectionDetails_Inspections")
            .OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<DeliveryDetail>()
            .WithMany()
            .HasForeignKey(item => item.DeliveryDetailId)
            .HasConstraintName("FK_DeliveryQualityInspectionDetails_DeliveryDetails")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(item => new
        {
            item.DeliveryQualityInspectionId,
            item.DeliveryDetailId,
            item.CheckName
        }).IsUnique();
    }
}
