using System.ComponentModel.DataAnnotations;

namespace CommercialWms.Api.Contracts.Products;

public sealed class ProductUnitInputRequest
{
    [Range(1, int.MaxValue)]
    public int UnitId { get; init; }

    [Range(typeof(decimal), "0.000001", "999999999999.999999")]
    public decimal ConversionToBase { get; init; }

    public bool IsBaseUnit { get; init; }
}

public sealed record ProductUnitManagementResponse(
    int UnitId,
    string UnitCode,
    string UnitName,
    decimal ConversionToBase,
    bool IsBaseUnit,
    bool IsInUse);

public sealed record ProductUnitsResponse(
    int ProductId,
    bool CanChangeBaseUnit,
    IReadOnlyList<ProductUnitManagementResponse> Units);
