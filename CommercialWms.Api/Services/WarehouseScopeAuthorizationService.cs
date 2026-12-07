using System.Security.Claims;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Services;

public sealed class WarehouseScopeAuthorizationService(CommercialWmsDbContext dbContext)
{
    public bool IsAdmin(ClaimsPrincipal user) => user.IsInRole(SystemRoles.Admin);

    public int[] GetWarehouseIds(ClaimsPrincipal user) =>
        user.FindAll("warehouse_scope")
            .Select(claim => claim.Value.Split(':', 2))
            .Where(parts => parts.Length == 2 && int.TryParse(parts[0], out _))
            .Select(parts => int.Parse(parts[0]))
            .Distinct()
            .ToArray();

    public int? GetEmployeeId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue("employee_id"), out var employeeId)
            ? employeeId
            : null;

    public bool HasWarehouseRole(ClaimsPrincipal user, int warehouseId, params string[] roles)
    {
        if (IsAdmin(user))
        {
            return true;
        }

        return user.FindAll("warehouse_scope").Any(claim =>
        {
            var parts = claim.Value.Split(':', 2);
            return parts.Length == 2
                && int.TryParse(parts[0], out var scopedWarehouseId)
                && scopedWarehouseId == warehouseId
                && (roles.Length == 0 || roles.Contains(parts[1], StringComparer.Ordinal));
        });
    }

    public bool HasAnyWarehouseRole(ClaimsPrincipal user) =>
        IsAdmin(user) || GetWarehouseIds(user).Length > 0;

    public bool HasAnyWarehouseRole(ClaimsPrincipal user, params string[] roles)
    {
        if (IsAdmin(user))
        {
            return true;
        }

        return user.FindAll("warehouse_scope").Any(claim =>
        {
            var parts = claim.Value.Split(':', 2);
            return parts.Length == 2 && roles.Contains(parts[1], StringComparer.Ordinal);
        });
    }

    public async Task<bool> CanAccessReceiptAsync(
        ClaimsPrincipal user,
        long receiptId,
        CancellationToken cancellationToken,
        params string[] roles)
    {
        if (IsAdmin(user))
        {
            return await dbContext.GoodsReceipts.AnyAsync(
                item => item.GoodsReceiptId == receiptId,
                cancellationToken);
        }

        var warehouseId = await dbContext.GoodsReceipts
            .Where(item => item.GoodsReceiptId == receiptId)
            .Select(item => (int?)item.WarehouseId)
            .SingleOrDefaultAsync(cancellationToken);
        return warehouseId.HasValue && HasWarehouseRole(user, warehouseId.Value, roles);
    }

    public async Task<bool> CanAccessDeliveryAsync(
        ClaimsPrincipal user,
        long deliveryId,
        CancellationToken cancellationToken,
        params string[] roles)
    {
        if (IsAdmin(user))
        {
            return await dbContext.Deliveries.AnyAsync(
                item => item.DeliveryId == deliveryId,
                cancellationToken);
        }

        var warehouseId = await dbContext.Deliveries
            .Where(item => item.DeliveryId == deliveryId)
            .Select(item => (int?)item.WarehouseId)
            .SingleOrDefaultAsync(cancellationToken);
        return warehouseId.HasValue && HasWarehouseRole(user, warehouseId.Value, roles);
    }

    public async Task<bool> CanAccessExternalDispatchAsync(
        ClaimsPrincipal user,
        long externalDispatchId,
        CancellationToken cancellationToken,
        params string[] roles)
    {
        var warehouseId = await dbContext.ExternalDispatches.AsNoTracking()
            .Where(item => item.ExternalDispatchId == externalDispatchId)
            .Select(item => (int?)item.WarehouseId)
            .SingleOrDefaultAsync(cancellationToken);
        return warehouseId.HasValue && HasWarehouseRole(user, warehouseId.Value, roles);
    }

    public async Task<bool> CanAccessOrderAsync(
        ClaimsPrincipal user,
        long orderId,
        CancellationToken cancellationToken,
        params string[] roles)
    {
        var order = await dbContext.SalesOrders.AsNoTracking()
            .Where(item => item.SalesOrderId == orderId)
            .Select(item => new { item.SalesOrderId, item.CreatedByEmployeeId })
            .SingleOrDefaultAsync(cancellationToken);
        if (order is null)
        {
            return false;
        }

        if (IsAdmin(user))
        {
            return true;
        }

        var scopes = GetWarehouseIds(user);
        var employeeId = GetEmployeeId(user);
        var deliveries = await dbContext.Deliveries.AsNoTracking()
            .Where(item => item.SalesOrderId == orderId)
            .Select(item => item.WarehouseId)
            .ToArrayAsync(cancellationToken);
        if (deliveries.Any(warehouseId => !scopes.Contains(warehouseId)))
        {
            return false;
        }

        var isCreator = employeeId.HasValue && order.CreatedByEmployeeId == employeeId;
        var hasDeliveryInScope = deliveries.Any(scopes.Contains);
        if (!isCreator && !hasDeliveryInScope)
        {
            return false;
        }

        if (roles.Length > 0)
        {
            return deliveries.Length > 0
                && deliveries.All(warehouseId => HasWarehouseRole(user, warehouseId, roles));
        }

        return true;
    }

    public async Task<int?> GetBinWarehouseIdAsync(int binId, CancellationToken cancellationToken)
    {
        return await (
            from bin in dbContext.WarehouseBins.AsNoTracking()
            join shelf in dbContext.WarehouseShelves.AsNoTracking() on bin.ShelfId equals shelf.ShelfId
            join rack in dbContext.WarehouseRacks.AsNoTracking() on shelf.RackId equals rack.RackId
            join aisle in dbContext.WarehouseAisles.AsNoTracking() on rack.AisleId equals aisle.AisleId
            join zone in dbContext.WarehouseZones.AsNoTracking() on aisle.ZoneId equals zone.ZoneId
            join warehouse in dbContext.Warehouses.AsNoTracking() on zone.WarehouseId equals warehouse.WarehouseId
            where bin.BinId == binId && bin.IsActive && warehouse.IsActive
            select (int?)warehouse.WarehouseId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> CanAccessStockAdjustmentAsync(
        ClaimsPrincipal user,
        long lotId,
        int binId,
        CancellationToken cancellationToken)
    {
        var warehouseId = await GetBinWarehouseIdAsync(binId, cancellationToken);
        return warehouseId.HasValue
            && await dbContext.InventoryLots.AnyAsync(item => item.LotId == lotId, cancellationToken)
            && HasWarehouseRole(user, warehouseId.Value, WarehouseAssignmentRoles.Manager);
    }

    public async Task<bool> CanAccessBinAsync(
        ClaimsPrincipal user,
        int binId,
        CancellationToken cancellationToken,
        params string[] roles)
    {
        var warehouseId = await GetBinWarehouseIdAsync(binId, cancellationToken);
        return warehouseId.HasValue && HasWarehouseRole(user, warehouseId.Value, roles);
    }

    public async Task<bool> CanAccessTransferAsync(
        ClaimsPrincipal user,
        int sourceBinId,
        int destinationBinId,
        CancellationToken cancellationToken)
    {
        var sourceWarehouseId = await GetBinWarehouseIdAsync(sourceBinId, cancellationToken);
        var destinationWarehouseId = await GetBinWarehouseIdAsync(destinationBinId, cancellationToken);
        if (!sourceWarehouseId.HasValue || !destinationWarehouseId.HasValue)
        {
            return false;
        }

        if (IsAdmin(user))
        {
            return true;
        }

        return sourceWarehouseId == destinationWarehouseId
            && HasWarehouseRole(user, sourceWarehouseId.Value, WarehouseAssignmentRoles.Manager);
    }
}
