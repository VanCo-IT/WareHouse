using CommercialWms.Api.Entities;

namespace CommercialWms.Api.Services;

public sealed record FunctionalPermissionDefinition(
    string Code,
    string ModuleCode,
    string ModuleName,
    string ActionName,
    string DisplayName,
    int SortOrder);

public sealed record FunctionalPermissionRoleDefinition(string RoleType, string Name, string DisplayName);

public static class FunctionalPermissionCatalog
{
    private sealed record ModuleDefinition(
        string Code,
        string Name,
        string[] Actions);

    private static readonly ModuleDefinition[] Modules =
    [
        new("dashboard", "Tổng quan", ["view"]),
        new("products", "Sản phẩm", ["view", "create", "update", "delete"]),
        new("categories", "Danh mục", ["view", "create", "update", "delete"]),
        new("brands", "Thương hiệu", ["view", "create", "update", "delete"]),
        new("countries", "Quốc gia", ["view", "create", "update", "delete"]),
        new("currencies", "Tiền tệ", ["view", "create", "update", "delete"]),
        new("customers", "Khách hàng", ["view", "create", "update", "delete"]),
        new("customer-addresses", "Địa chỉ khách hàng", ["view", "create", "update", "delete"]),
        new("customer-types", "Loại khách hàng", ["view", "create", "update", "delete"]),
        new("suppliers", "Nhà cung cấp", ["view", "create", "update", "delete", "update-status", "add-product", "remove-product"]),
        new("supplier-contacts", "Liên hệ nhà cung cấp", ["view", "create", "update", "delete"]),
        new("manufacturers", "Nhà sản xuất", ["view", "create", "update", "delete"]),
        new("units", "Đơn vị tính", ["view", "create", "update", "delete"]),
        new("warehouses", "Kho", ["view", "create", "update", "delete", "update-hierarchy", "assign", "unassign"]),
        new("warehouse-zones", "Khu vực kho", ["view", "create", "update", "delete"]),
        new("warehouse-aisles", "Lối đi kho", ["view", "create", "update", "delete"]),
        new("warehouse-racks", "Kệ kho", ["view", "create", "update", "delete"]),
        new("warehouse-shelves", "Tầng kệ kho", ["view", "create", "update", "delete"]),
        new("warehouse-bins", "Ô chứa kho", ["view", "create", "update", "delete"]),
        new("employees", "Nhân viên", ["view", "create", "update", "delete", "deactivate"]),
        new("inventory", "Tồn kho", ["view", "create-adjustment", "create-transfer"]),
        new("receiving", "Nhập hàng", ["view", "create", "update", "submit", "approve", "reject", "confirm", "cancel", "check-in", "quality-inspection"]),
        new("outbound", "Xuất hàng", ["view", "create", "update", "approve", "confirm", "cancel", "prepare", "quality-inspection", "ship", "delivered"]),
        new("requests", "Yêu cầu kho", ["view", "create", "update", "submit", "approve", "reject", "transfer-response", "change-source", "create-transfer", "ship", "receive", "quality", "start", "cancel"]),
        new("external-dispatches", "Xuất hàng ngoài", ["view", "create", "approve", "pick", "quality-inspection", "ship", "delivered", "cancel"]),
        new("reports", "Báo cáo", ["view", "export"]),
        new("notifications", "Thông báo", ["view", "mark-read", "mark-all-read"]),
        new("admin-users", "Quản lý tài khoản", ["view", "create", "update", "roles"]),
        new("admin-warehouses", "Quản trị phân công kho", ["view", "update-hierarchy", "assign", "unassign"]),
        new("admin-audit-logs", "Nhật ký kiểm toán", ["view"])
    ];

    private static readonly Dictionary<string, string> ActionNames = new(StringComparer.Ordinal)
    {
        ["view"] = "Xem",
        ["create"] = "Thêm",
        ["update"] = "Sửa",
        ["delete"] = "Xóa",
        ["update-status"] = "Đổi trạng thái",
        ["update-hierarchy"] = "Thay đổi phân cấp kho",
        ["assign"] = "Phân công",
        ["unassign"] = "Kết thúc phân công",
        ["deactivate"] = "Vô hiệu hóa",
        ["create-adjustment"] = "Điều chỉnh tồn",
        ["create-transfer"] = "Tạo điều chuyển",
        ["submit"] = "Gửi duyệt",
        ["approve"] = "Phê duyệt",
        ["reject"] = "Từ chối",
        ["confirm"] = "Xác nhận",
        ["cancel"] = "Hủy",
        ["check-in"] = "Kiểm nhận",
        ["quality-inspection"] = "Kiểm tra chất lượng",
        ["prepare"] = "Soạn hàng",
        ["ship"] = "Xuất hàng",
        ["delivered"] = "Xác nhận giao hàng",
        ["pick"] = "Bắt đầu lấy hàng",
        ["transfer-response"] = "Phản hồi điều chuyển",
        ["change-source"] = "Đổi kho nguồn",
        ["receive"] = "Nhận điều chuyển",
        ["quality"] = "Ghi nhận kiểm tra chất lượng",
        ["start"] = "Bắt đầu xử lý",
        ["mark-read"] = "Đánh dấu đã đọc",
        ["mark-all-read"] = "Đánh dấu tất cả đã đọc",
        ["roles"] = "Quản lý system role",
        ["export"] = "Xuất",
        ["add-product"] = "Thêm sản phẩm",
        ["remove-product"] = "Gỡ sản phẩm"
    };

    public static IReadOnlyList<FunctionalPermissionDefinition> All { get; } =
        Modules.SelectMany((module, moduleIndex) => module.Actions.Select((action, actionIndex) =>
        {
            var code = $"{module.Code}.{action}";
            return new FunctionalPermissionDefinition(
                code,
                module.Code,
                module.Name,
                ActionNames[action],
                $"{module.Name} — {ActionNames[action]}",
                moduleIndex * 100 + actionIndex);
        })).ToArray();

    public static IReadOnlyList<FunctionalPermissionRoleDefinition> Roles { get; } =
    [
        new(FunctionalPermissionRoleTypes.System, SystemRoles.Admin, "Admin (nghiệp vụ)"),
        new(FunctionalPermissionRoleTypes.System, SystemRoles.AreaManager, "AreaManager"),
        new(FunctionalPermissionRoleTypes.System, SystemRoles.Accounting, "Accounting"),
        new(FunctionalPermissionRoleTypes.System, SystemRoles.VanCoTester, "VanCoTester"),
        new(FunctionalPermissionRoleTypes.Warehouse, WarehouseAssignmentRoles.Staff, "Staff"),
        new(FunctionalPermissionRoleTypes.Warehouse, WarehouseAssignmentRoles.Manager, "Manager"),
        new(FunctionalPermissionRoleTypes.Warehouse, WarehouseAssignmentRoles.QualityControl, "QC")
    ];

    public static string? ResolvePermissionCode(string controllerName, string actionName)
    {
        var moduleCode = controllerName switch
        {
            "AdminUsers" => "admin-users",
            "AdminWarehouses" => "admin-warehouses",
            "AdminAuditLogs" => "admin-audit-logs",
            "Products" => "products",
            "Categories" => "categories",
            "Brands" => "brands",
            "Countries" => "countries",
            "Currencies" => "currencies",
            "Customers" => "customers",
            "CustomerAddresses" => "customer-addresses",
            "CustomerTypes" => "customer-types",
            "Suppliers" => "suppliers",
            "SupplierContacts" => "supplier-contacts",
            "Manufacturers" => "manufacturers",
            "Units" => "units",
            "Warehouses" => "warehouses",
            "WarehouseZones" => "warehouse-zones",
            "WarehouseAisles" => "warehouse-aisles",
            "WarehouseRacks" => "warehouse-racks",
            "WarehouseShelves" => "warehouse-shelves",
            "WarehouseBins" => "warehouse-bins",
            "Employees" => "employees",
            "Inventory" => "inventory",
            "Receiving" => "receiving",
            "Outbound" => "outbound",
            "Requests" => "requests",
            "ExternalDispatch" => "external-dispatches",
            "Reports" => "reports",
            "Notifications" => "notifications",
            _ => null
        };
        if (moduleCode is null)
        {
            return null;
        }

        var actionCode = ResolveActionCode(actionName);
        var code = $"{moduleCode}.{actionCode}";
        return All.Any(item => item.Code == code) ? code : null;
    }

    private static string ResolveActionCode(string actionName)
    {
        if (actionName.StartsWith("Get", StringComparison.Ordinal))
        {
            return "view";
        }

        if (actionName == "CreateAssignment")
        {
            return "assign";
        }

        if (actionName == "UpdateHierarchy")
        {
            return "update-hierarchy";
        }

        if (actionName == "UpdateUserRoles")
        {
            return "roles";
        }

        if (actionName.StartsWith("Create", StringComparison.Ordinal))
        {
            return actionName switch
            {
                "CreateAdjustment" => "create-adjustment",
                "CreateTransfer" => "create-transfer",
                "CreateStockTransfer" => "create-transfer",
                _ => "create"
            };
        }

        if (actionName.StartsWith("Delete", StringComparison.Ordinal))
        {
            return "delete";
        }

        if (actionName.StartsWith("Update", StringComparison.Ordinal))
        {
            return actionName switch
            {
                "UpdateSupplierStatus" => "update-status",
                _ => "update"
            };
        }

        return actionName switch
        {
            "DeactivateEmployee" => "deactivate",
            "SubmitPurchaseOrder" or "SubmitGoodsReceipt" or "SubmitRequest" => "submit",
            "ApprovePurchaseOrder" or "ApproveGoodsReceipt" or "ApproveOrder"
                or "ApproveDispatch" => "approve",
            "RejectGoodsReceipt" or "RejectRequest" or "ReturnGoodsReceipt" => "reject",
            "ConfirmGoodsReceipt" or "ConfirmOrder" => "confirm",
            "CancelPurchaseOrder" or "CancelGoodsReceipt" or "CancelOrder"
                or "CancelDelivery" or "CancelRequest" or "CancelDispatch" => "cancel",
            "SaveCheckIn" => "check-in",
            "SaveQualityInspection" or "SaveDeliveryQualityInspection" => "quality-inspection",
            "StartPicking" => "pick",
            "PrepareDelivery" => "prepare",
            "ShipDelivery" or "ShipDispatch" or "ShipStockTransfer" => "ship",
            "MarkDelivered" => "delivered",
            "RespondToTransfer" => "transfer-response",
            "ChangeTransferSource" => "change-source",
            "ReceiveStockTransfer" => "receive",
            "RecordStockTransferQuality" => "quality",
            "StartRequest" => "start",
            "ApproveRequest" => "approve",
            "MarkRead" => "mark-read",
            "MarkAllRead" => "mark-all-read",
            "AddSupplierProduct" => "add-product",
            "RemoveSupplierProduct" => "remove-product",
            "CreateAssignment" => "assign",
            "EndAssignment" => "unassign",
            "ExportReport" => "export",
            _ => string.Empty
        };
    }
}

public static class FunctionalPermissionDefaults
{
    private static readonly string[] ReadModules =
    [
        "dashboard", "products", "categories", "brands", "countries", "currencies", "customers",
        "customer-addresses", "customer-types", "suppliers", "supplier-contacts",
        "manufacturers", "units", "warehouses", "inventory", "receiving",
        "outbound", "requests", "external-dispatches", "reports", "notifications"
    ];

    private static readonly string[] StaffActions =
    [
        "receiving.create", "receiving.check-in", "receiving.submit",
        "outbound.create", "outbound.confirm", "outbound.prepare", "outbound.ship", "outbound.delivered",
        "requests.create", "requests.update", "requests.submit", "requests.transfer-response",
        "requests.create-transfer", "requests.ship", "requests.receive", "requests.quality",
        "requests.start", "requests.cancel",
        "external-dispatches.create", "external-dispatches.pick",
        "external-dispatches.ship", "external-dispatches.delivered",
        "notifications.mark-read", "notifications.mark-all-read"
    ];

    private static readonly string[] ManagerActions =
    [
        "inventory.create-adjustment", "inventory.create-transfer",
        "receiving.approve", "receiving.reject", "receiving.confirm",
        "receiving.cancel", "receiving.quality-inspection",
        "outbound.approve", "outbound.cancel", "outbound.quality-inspection",
        "requests.approve", "requests.reject", "requests.change-source",
        "external-dispatches.approve", "external-dispatches.cancel"
    ];

    public static IReadOnlyList<(string RoleType, string RoleName, string PermissionCode)> Grants { get; } =
        BuildGrants();

    private static IReadOnlyList<(string RoleType, string RoleName, string PermissionCode)> BuildGrants()
    {
        var grants = new HashSet<(string RoleType, string RoleName, string PermissionCode)>();
        void Add(string type, string role, IEnumerable<string> permissions)
        {
            foreach (var permission in permissions)
            {
                if (FunctionalPermissionCatalog.All.Any(item => item.Code == permission))
                {
                    grants.Add((type, role, permission));
                }
            }
        }

        var operationalViews = ReadModules.Select(module => $"{module}.view").ToArray();
        Add(FunctionalPermissionRoleTypes.Warehouse, WarehouseAssignmentRoles.Staff,
            operationalViews.Concat(["dashboard.view"]).Concat(StaffActions));
        Add(FunctionalPermissionRoleTypes.Warehouse, WarehouseAssignmentRoles.Manager,
            operationalViews.Concat(["dashboard.view"]).Concat(StaffActions).Concat(ManagerActions));
        Add(FunctionalPermissionRoleTypes.Warehouse, WarehouseAssignmentRoles.QualityControl,
        [
            "dashboard.view", "products.view", "inventory.view", "receiving.view",
            "outbound.view", "external-dispatches.view", "warehouses.view",
            "receiving.quality-inspection", "outbound.quality-inspection",
            "external-dispatches.quality-inspection"
        ]);
        Add(FunctionalPermissionRoleTypes.System, SystemRoles.Admin,
            FunctionalPermissionCatalog.All
                .Where(item => item.Code == "dashboard.view"
                    || (item.ActionName == "Xem" && !item.ModuleCode.StartsWith("admin-", StringComparison.Ordinal)))
                .Select(item => item.Code));
        Add(FunctionalPermissionRoleTypes.System, SystemRoles.AreaManager,
        [
            "dashboard.view", "products.view", "inventory.view", "warehouses.view",
            "receiving.view", "outbound.view", "requests.view", "external-dispatches.view",
            "reports.view", "requests.approve", "requests.reject", "requests.change-source"
        ]);
        Add(FunctionalPermissionRoleTypes.System, SystemRoles.Accounting,
        [
            "dashboard.view", "products.view", "customers.view", "customer-addresses.view",
            "customer-types.view", "suppliers.view", "reports.view", "outbound.view"
        ]);
        Add(FunctionalPermissionRoleTypes.System, SystemRoles.VanCoTester,
        [
            "products.view", "receiving.view", "outbound.view"
        ]);

        return grants.OrderBy(item => item.RoleType, StringComparer.Ordinal)
            .ThenBy(item => item.RoleName, StringComparer.Ordinal)
            .ThenBy(item => item.PermissionCode, StringComparer.Ordinal)
            .ToArray();
    }
}
