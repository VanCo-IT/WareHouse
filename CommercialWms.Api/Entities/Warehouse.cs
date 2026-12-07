namespace CommercialWms.Api.Entities;

public sealed class Warehouse
{
    public int WarehouseId { get; set; }
    public int? ParentWarehouseId { get; set; }
    public string WarehouseType { get; set; } = WarehouseTypes.Unclassified;
    public string WarehouseCode { get; set; } = null!;
    public string WarehouseName { get; set; } = null!;
    public string Address { get; set; } = null!;
    public bool IsActive { get; set; } = true;
}

public static class WarehouseTypes
{
    public const string Unclassified = "Unclassified";
    public const string Central = "Central";
    public const string Branch = "Branch";

    public static bool IsValid(string value) =>
        value is Unclassified or Central or Branch;
}
