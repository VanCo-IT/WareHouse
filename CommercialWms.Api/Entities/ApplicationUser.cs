using Microsoft.AspNetCore.Identity;

namespace CommercialWms.Api.Entities;

public sealed class ApplicationUser : IdentityUser<int>
{
    public ApplicationUser()
    {
        LockoutEnabled = true;
    }

    public int? EmployeeId { get; set; }
    public bool IsActive { get; set; } = true;
}
