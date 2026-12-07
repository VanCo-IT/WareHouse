using System.ComponentModel.DataAnnotations;

namespace CommercialWms.Api.Contracts.CustomerTypes;

public sealed record CustomerTypeCreateRequest
{
    [Required, StringLength(30, MinimumLength = 1)]
    public string TypeCode { get; init; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 1)]
    public string TypeName { get; init; } = string.Empty;
}
