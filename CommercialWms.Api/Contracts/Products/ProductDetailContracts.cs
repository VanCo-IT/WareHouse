namespace CommercialWms.Api.Contracts.Products;

public sealed record ProductDetailResponse(
    ProductResponse Product,
    IReadOnlyList<ProductUnitDetailResponse> Units,
    IReadOnlyList<ProductStorageRequirementResponse> StorageRequirements);

public sealed record ProductUnitDetailResponse(
    int UnitId,
    string UnitCode,
    string UnitName,
    decimal ConversionToBase,
    bool IsBaseUnit);

public sealed record ProductStorageRequirementResponse(
    decimal? MinTemperatureC,
    decimal? MaxTemperatureC,
    string? StorageNote,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);
