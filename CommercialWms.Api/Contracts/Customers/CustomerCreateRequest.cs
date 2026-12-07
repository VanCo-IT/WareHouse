using System.ComponentModel.DataAnnotations;

namespace CommercialWms.Api.Contracts.Customers;

public sealed record CustomerCreateRequest
{
    [Required, StringLength(30, MinimumLength = 1)]
    public string CustomerCode { get; init; } = string.Empty;

    [Required, StringLength(180, MinimumLength = 1)]
    public string CustomerName { get; init; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int CustomerTypeId { get; init; }

    [StringLength(40)]
    public string? TaxCode { get; init; }

    [StringLength(30)]
    public string? Phone { get; init; }

    [EmailAddress, StringLength(150)]
    public string? Email { get; init; }

    public bool? IsActive { get; init; }
}
