using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(user => user.EmployeeId)
            .HasColumnType("int")
            .IsRequired(false);
        builder.Property(user => user.IsActive)
            .HasColumnType("bit")
            .HasDefaultValue(true)
            .IsRequired();

        builder.HasOne<Employee>()
            .WithMany()
            .HasForeignKey(user => user.EmployeeId)
            .HasConstraintName("FK_AspNetUsers_Employees")
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(user => user.EmployeeId)
            .IsUnique()
            .HasFilter("[EmployeeId] IS NOT NULL")
            .HasDatabaseName("UX_AspNetUsers_EmployeeId");
    }
}
