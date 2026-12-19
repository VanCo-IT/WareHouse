using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommercialWms.Api.Data.Configurations;

public sealed class FunctionalPermissionConfiguration : IEntityTypeConfiguration<FunctionalPermission>
{
    public void Configure(EntityTypeBuilder<FunctionalPermission> builder)
    {
        builder.ToTable("FunctionalPermissions");
        builder.HasKey(item => item.Code);
        builder.Property(item => item.Code).HasColumnType("varchar(120)").HasMaxLength(120).IsUnicode(false);
        builder.Property(item => item.ModuleCode).HasColumnType("varchar(80)").HasMaxLength(80).IsUnicode(false);
        builder.Property(item => item.ModuleName).HasMaxLength(100).IsRequired();
        builder.Property(item => item.ActionName).HasMaxLength(100).IsRequired();
        builder.Property(item => item.DisplayName).HasMaxLength(160).IsRequired();
        builder.Property(item => item.IsActive).HasDefaultValue(true).IsRequired();
        builder.Property(item => item.ControllerName).HasMaxLength(100);
        builder.Property(item => item.EndpointActionName).HasMaxLength(120);
        builder.HasIndex(item => new { item.ModuleCode, item.SortOrder });
        builder.HasIndex(item => new { item.ControllerName, item.EndpointActionName })
            .IsUnique()
            .HasFilter("[IsActive] = 1 AND [ControllerName] IS NOT NULL AND [EndpointActionName] IS NOT NULL");
        builder.HasData(FunctionalPermissionCatalog.All.Select(item => new FunctionalPermission
        {
            Code = item.Code,
            ModuleCode = item.ModuleCode,
            ModuleName = item.ModuleName,
            ActionName = item.ActionName,
            DisplayName = item.DisplayName,
            SortOrder = item.SortOrder,
            IsActive = true,
            ControllerName = null,
            EndpointActionName = null
        }));
    }
}

public sealed class FunctionalPermissionRoleGrantConfiguration : IEntityTypeConfiguration<FunctionalPermissionRoleGrant>
{
    public void Configure(EntityTypeBuilder<FunctionalPermissionRoleGrant> builder)
    {
        builder.ToTable("FunctionalPermissionRoleGrants");
        builder.HasKey(item => new { item.RoleType, item.RoleName, item.PermissionCode });
        builder.Property(item => item.RoleType).HasColumnType("varchar(20)").HasMaxLength(20).IsUnicode(false);
        builder.Property(item => item.RoleName).HasColumnType("varchar(80)").HasMaxLength(80).IsUnicode(false);
        builder.Property(item => item.PermissionCode).HasColumnType("varchar(120)").HasMaxLength(120).IsUnicode(false);
        builder.Property(item => item.IsGranted).IsRequired();
        builder.HasOne<FunctionalPermission>()
            .WithMany()
            .HasForeignKey(item => item.PermissionCode)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasData(FunctionalPermissionDefaults.Grants.Select((item, index) => new
        {
            RoleType = item.RoleType,
            RoleName = item.RoleName,
            PermissionCode = item.PermissionCode,
            IsGranted = true
        }));
    }
}

public sealed class FunctionalPermissionUserOverrideConfiguration : IEntityTypeConfiguration<FunctionalPermissionUserOverride>
{
    public void Configure(EntityTypeBuilder<FunctionalPermissionUserOverride> builder)
    {
        builder.ToTable("FunctionalPermissionUserOverrides");
        builder.HasKey(item => new { item.UserId, item.PermissionCode });
        builder.Property(item => item.PermissionCode).HasColumnType("varchar(120)").HasMaxLength(120).IsUnicode(false);
        builder.Property(item => item.IsGranted).IsRequired();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<FunctionalPermission>()
            .WithMany()
            .HasForeignKey(item => item.PermissionCode)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
