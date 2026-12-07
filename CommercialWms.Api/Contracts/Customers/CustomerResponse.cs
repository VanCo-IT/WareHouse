namespace CommercialWms.Api.Contracts.Customers;

public sealed record CustomerResponse(
    int CustomerId,
    string CustomerCode,
    string CustomerName,
    int CustomerTypeId,
    string CustomerTypeCode,
    string CustomerTypeName,
    string? TaxCode,
    string? Phone,
    string? Email,
    bool IsActive);
