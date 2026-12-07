using System.ComponentModel.DataAnnotations;

namespace CommercialWms.Api.Contracts.CustomerAddresses;

public sealed record CustomerAddressUpdateRequest
{
    [Required, StringLength(300, MinimumLength = 1)]
    public string AddressLine { get; init; } = string.Empty;

    [StringLength(100)]
    public string? Province { get; init; }

    [StringLength(100)]
    public string? District { get; init; }

    public bool IsDefault { get; init; }
}
