namespace CommercialWms.Api.Contracts.CustomerAddresses;

public sealed record CustomerAddressResponse(
    int AddressId,
    int CustomerId,
    string AddressLine,
    string? Province,
    string? District,
    bool IsDefault);
