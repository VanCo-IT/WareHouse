using System.ComponentModel.DataAnnotations;

namespace CommercialWms.Api.Contracts.Warehouses;

public sealed record WarehouseHierarchyUpdateRequest
{
    [Required, RegularExpression("^(Unclassified|Central|Branch)$")]
    public string WarehouseType { get; init; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int? ParentWarehouseId { get; init; }
}

public sealed record WarehouseAssignmentCreateRequest
{
    [Range(1, int.MaxValue)]
    public int EmployeeId { get; init; }

    [Required, RegularExpression("^(Manager|Staff|QualityControl)$")]
    public string AssignmentRole { get; init; } = string.Empty;

    public DateOnly AssignedFrom { get; init; }
}

public sealed record WarehouseAssignmentResponse(
    long WarehouseEmployeeId,
    int WarehouseId,
    int EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    string AssignmentRole,
    DateOnly AssignedFrom,
    DateOnly? AssignedTo);
