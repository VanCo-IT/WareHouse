using System.Data;
using System.Globalization;
using System.Text.Json;
using CommercialWms.Api.Contracts.ExternalDispatch;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Services;

internal sealed class ExternalDispatchOperationException(int statusCode, string title, string detail)
    : Exception(detail)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
}

public sealed class ExternalDispatchService(CommercialWmsDbContext dbContext) : IExternalDispatchService
{
    private const string Draft = "Draft";
    private const string Approved = "Approved";
    private const string Picking = "Picking";
    private const string Shipped = "Shipped";
    private const string Delivered = "Delivered";
    private const string Cancelled = "Cancelled";

    public async Task<IReadOnlyList<ExternalDispatchListItemResponse>> GetDispatchesAsync(
        string? status,
        CancellationToken cancellationToken,
        int[]? warehouseScopeIds = null)
    {
        var query =
            from dispatch in dbContext.ExternalDispatches.AsNoTracking()
            join warehouse in dbContext.Warehouses.AsNoTracking()
                on dispatch.WarehouseId equals warehouse.WarehouseId
            select new { dispatch, warehouse };
        if (warehouseScopeIds is not null)
        {
            if (warehouseScopeIds.Length == 0)
            {
                return [];
            }

            query = query.Where(row => warehouseScopeIds.Contains(row.dispatch.WarehouseId));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var value = status.Trim();
            if (!IsStatus(value))
            {
                throw InvalidInput("The external-dispatch status is not supported.");
            }

            query = query.Where(row => row.dispatch.Status == value);
        }

        return await query
            .OrderByDescending(row => row.dispatch.CreatedAt)
            .ThenByDescending(row => row.dispatch.ExternalDispatchId)
            .Select(row => new ExternalDispatchListItemResponse(
                row.dispatch.ExternalDispatchId,
                row.dispatch.DispatchNumber,
                row.warehouse.WarehouseId,
                row.warehouse.WarehouseCode,
                row.dispatch.RecipientName,
                row.dispatch.Status,
                row.dispatch.CreatedAt,
                dbContext.ExternalDispatchDetails.Count(item =>
                    item.ExternalDispatchId == row.dispatch.ExternalDispatchId)))
            .Take(200)
            .ToListAsync(cancellationToken);
    }

    public async Task<ExternalDispatchResponse> GetDispatchAsync(
        long id,
        CancellationToken cancellationToken,
        int[]? warehouseScopeIds = null)
    {
        var header = await (
            from record in dbContext.ExternalDispatches.AsNoTracking()
            join warehouse in dbContext.Warehouses.AsNoTracking()
                on record.WarehouseId equals warehouse.WarehouseId
            where record.ExternalDispatchId == id
                && (warehouseScopeIds == null || warehouseScopeIds.Contains(record.WarehouseId))
            select new { dispatch = record, warehouse })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw NotFound("The external dispatch was not found.");

        var lines = await (
            from detail in dbContext.ExternalDispatchDetails.AsNoTracking()
            join product in dbContext.Products.AsNoTracking() on detail.ProductId equals product.ProductId
            join unit in dbContext.Units.AsNoTracking() on detail.UnitId equals unit.UnitId
            join lot in dbContext.InventoryLots.AsNoTracking() on detail.LotId equals lot.LotId
            join bin in dbContext.WarehouseBins.AsNoTracking() on detail.BinId equals bin.BinId
            where detail.ExternalDispatchId == id && lot.ProductId == detail.ProductId
            orderby detail.ExternalDispatchDetailId
            select new ExternalDispatchLineResponse(
                detail.ExternalDispatchDetailId,
                product.ProductId,
                product.SKU,
                product.ProductName,
                unit.UnitId,
                unit.UnitCode,
                lot.LotId,
                lot.LotCode,
                bin.BinId,
                bin.BinCode,
                detail.PlannedQuantity,
                detail.QcPassedQuantity,
                detail.ActualShippedQuantity))
            .ToListAsync(cancellationToken);
        var detailCount = await dbContext.ExternalDispatchDetails.CountAsync(
            item => item.ExternalDispatchId == id,
            cancellationToken);
        if (lines.Count != detailCount)
        {
            throw Conflict("The external dispatch contains a detail with an invalid product, unit, lot, or bin.");
        }

        var inspections = await dbContext.ExternalDispatchQualityInspections.AsNoTracking()
            .Where(item => item.ExternalDispatchId == id)
            .OrderByDescending(item => item.InspectedAt)
            .ThenByDescending(item => item.ExternalDispatchQualityInspectionId)
            .Select(item => new
            {
                item.ExternalDispatchQualityInspectionId,
                item.InspectionNumber,
                item.InspectedAt,
                item.InspectorEmployeeId,
                item.Result,
                item.Note
            })
            .ToListAsync(cancellationToken);
        var history = new List<ExternalDispatchQualityInspectionResponse>();
        if (inspections.Count > 0)
        {
            var inspectionIds = inspections.Select(item => item.ExternalDispatchQualityInspectionId).ToArray();
            var checks = await dbContext.ExternalDispatchQualityInspectionDetails.AsNoTracking()
                .Where(item => inspectionIds.Contains(item.ExternalDispatchQualityInspectionId))
                .OrderBy(item => item.ExternalDispatchQualityInspectionDetailId)
                .Select(item => new
                {
                    item.ExternalDispatchQualityInspectionId,
                    Check = new ExternalDispatchQualityCheckResponse(
                        item.ExternalDispatchQualityInspectionDetailId,
                        item.ExternalDispatchDetailId,
                        item.CheckName,
                        item.Result,
                        item.QcPassedQuantity,
                        item.Note)
                })
                .ToListAsync(cancellationToken);
            var checksByInspection = checks
                .GroupBy(item => item.ExternalDispatchQualityInspectionId)
                .ToDictionary(group => group.Key, group => group.Select(item => item.Check).ToArray());
            history.AddRange(inspections.Select(item => new ExternalDispatchQualityInspectionResponse(
                item.ExternalDispatchQualityInspectionId,
                item.InspectionNumber,
                item.InspectedAt,
                item.InspectorEmployeeId,
                item.Result,
                item.Note,
                checksByInspection.GetValueOrDefault(item.ExternalDispatchQualityInspectionId, []))));
        }

        var dispatch = header.dispatch;
        return new ExternalDispatchResponse(
            dispatch.ExternalDispatchId,
            dispatch.DispatchNumber,
            header.warehouse.WarehouseId,
            header.warehouse.WarehouseCode,
            header.warehouse.WarehouseName,
            dispatch.RecipientName,
            dispatch.RecipientAddress,
            dispatch.Reason,
            dispatch.Status,
            dispatch.CreatedAt,
            dispatch.CreatedByEmployeeId,
            dispatch.ApprovedAt,
            dispatch.ApprovedByEmployeeId,
            dispatch.ShippedAt,
            dispatch.ShippedByEmployeeId,
            dispatch.DeliveredAt,
            dispatch.DeliveredByEmployeeId,
            lines,
            history);
    }

    public async Task<ExternalDispatchResponse> CreateDispatchAsync(
        CreateExternalDispatchRequest request,
        int? createdByEmployeeId,
        CancellationToken cancellationToken)
    {
        ValidateCreateRequest(request);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        if (!await dbContext.Warehouses.AnyAsync(
                item => item.WarehouseId == request.WarehouseId && item.IsActive,
                cancellationToken))
        {
            throw InvalidReference("Select an active source warehouse.");
        }

        await EnsureActiveEmployeeAsync(createdByEmployeeId, cancellationToken);
        var productIds = request.Lines.Select(item => item.ProductId).Distinct().ToArray();
        var unitPairs = request.Lines.Select(item => (item.ProductId, item.UnitId)).Distinct().ToArray();
        var validUnits = await (
            from link in dbContext.ProductUnits
            join product in dbContext.Products on link.ProductId equals product.ProductId
            join unit in dbContext.Units on link.UnitId equals unit.UnitId
            where productIds.Contains(link.ProductId)
                && product.IsActive
                && unit.IsActive
                && link.ConversionToBase > 0
            select new { link.ProductId, link.UnitId })
            .ToListAsync(cancellationToken);
        if (unitPairs.Any(pair => !validUnits.Any(
                row => row.ProductId == pair.ProductId && row.UnitId == pair.UnitId)))
        {
            throw InvalidReference("Every dispatch line must use an active product and one of its configured units.");
        }

        var lotIds = request.Lines.Select(item => item.LotId).Distinct().ToArray();
        var lots = await dbContext.InventoryLots
            .Where(item => lotIds.Contains(item.LotId))
            .ToDictionaryAsync(item => item.LotId, cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (request.Lines.Any(item => !lots.TryGetValue(item.LotId, out var lot)
                || lot.ProductId != item.ProductId
                || (lot.ExpiryDate.HasValue && lot.ExpiryDate.Value < today)))
        {
            throw InvalidReference("Every selected lot must be unexpired and belong to its dispatch-line product.");
        }

        var binIds = request.Lines.Select(item => item.BinId).Distinct().ToArray();
        var binWarehouses = await (
            from bin in dbContext.WarehouseBins
            join shelf in dbContext.WarehouseShelves on bin.ShelfId equals shelf.ShelfId
            join rack in dbContext.WarehouseRacks on shelf.RackId equals rack.RackId
            join aisle in dbContext.WarehouseAisles on rack.AisleId equals aisle.AisleId
            join zone in dbContext.WarehouseZones on aisle.ZoneId equals zone.ZoneId
            where binIds.Contains(bin.BinId) && bin.IsActive
            select new { bin.BinId, zone.WarehouseId })
            .ToDictionaryAsync(item => item.BinId, item => item.WarehouseId, cancellationToken);
        if (binIds.Any(binId => !binWarehouses.TryGetValue(binId, out var warehouseId)
                || warehouseId != request.WarehouseId))
        {
            throw InvalidReference("Every selected bin must be active and belong to the source warehouse.");
        }

        var now = DateTime.UtcNow;
        var dispatch = new ExternalDispatch
        {
            DispatchNumber = GenerateNumber(),
            WarehouseId = request.WarehouseId,
            RecipientName = request.RecipientName.Trim(),
            RecipientAddress = request.RecipientAddress.Trim(),
            Reason = request.Reason.Trim(),
            Status = Draft,
            CreatedAt = now,
            CreatedByEmployeeId = createdByEmployeeId
        };
        dbContext.ExternalDispatches.Add(dispatch);
        await dbContext.SaveChangesAsync(cancellationToken);
        foreach (var line in request.Lines)
        {
            dbContext.ExternalDispatchDetails.Add(new ExternalDispatchDetail
            {
                ExternalDispatchId = dispatch.ExternalDispatchId,
                ProductId = line.ProductId,
                UnitId = line.UnitId,
                LotId = line.LotId,
                BinId = line.BinId,
                PlannedQuantity = line.PlannedQuantity,
                QcPassedQuantity = 0
            });
        }

        dbContext.AuditLogs.Add(CreateAuditLog(
            createdByEmployeeId,
            "ExternalDispatchCreated",
            dispatch.ExternalDispatchId,
            null,
            new
            {
                dispatch.DispatchNumber,
                dispatch.WarehouseId,
                dispatch.RecipientName,
                dispatch.RecipientAddress,
                dispatch.Reason,
                LineCount = request.Lines.Count
            },
            now));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetDispatchAsync(dispatch.ExternalDispatchId, cancellationToken);
    }

    public async Task<ExternalDispatchResponse> ApproveDispatchAsync(
        long id,
        int? approvedByEmployeeId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var dispatch = await GetTrackedDispatchAsync(id, cancellationToken);
        if (dispatch.Status != Draft)
        {
            throw Conflict("Only a draft external dispatch can be approved.");
        }

        await EnsureActiveEmployeeAsync(approvedByEmployeeId, cancellationToken);
        if (!await dbContext.ExternalDispatchDetails.AnyAsync(
                item => item.ExternalDispatchId == id,
                cancellationToken))
        {
            throw Conflict("An external dispatch without lines cannot be approved.");
        }

        var now = DateTime.UtcNow;
        dispatch.Status = Approved;
        dispatch.ApprovedAt = now;
        dispatch.ApprovedByEmployeeId = approvedByEmployeeId;
        dbContext.AuditLogs.Add(CreateAuditLog(
            approvedByEmployeeId,
            "ExternalDispatchApproved",
            id,
            new { Status = Draft },
            new { Status = Approved, dispatch.ApprovedAt, dispatch.ApprovedByEmployeeId },
            now));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetDispatchAsync(id, cancellationToken);
    }

    public async Task<ExternalDispatchResponse> StartPickingAsync(
        long id,
        int? startedByEmployeeId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var dispatch = await GetTrackedDispatchAsync(id, cancellationToken);
        if (dispatch.Status != Approved)
        {
            throw Conflict("Only an approved external dispatch can reserve stock and enter picking.");
        }

        await EnsureActiveEmployeeAsync(startedByEmployeeId, cancellationToken);
        var allocations = await (
            from detail in dbContext.ExternalDispatchDetails
            join productUnit in dbContext.ProductUnits
                on new { detail.ProductId, detail.UnitId } equals new { productUnit.ProductId, productUnit.UnitId }
            join product in dbContext.Products on detail.ProductId equals product.ProductId
            join unit in dbContext.Units on detail.UnitId equals unit.UnitId
            select new
            {
                Detail = detail,
                productUnit.ConversionToBase,
                product.IsActive,
                UnitIsActive = unit.IsActive
            })
            .Where(row => row.Detail.ExternalDispatchId == id)
            .ToListAsync(cancellationToken);
        var detailCount = await dbContext.ExternalDispatchDetails.CountAsync(
            item => item.ExternalDispatchId == id,
            cancellationToken);
        if (allocations.Count == 0 || allocations.Count != detailCount
            || allocations.Any(item => item.ConversionToBase <= 0 || !item.IsActive || !item.UnitIsActive))
        {
            throw Conflict("Every external-dispatch line must have an active product, unit, and valid product-unit conversion.");
        }

        var lotIds = allocations.Select(item => item.Detail.LotId).Distinct().ToArray();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var validLots = await dbContext.InventoryLots
            .Where(item => lotIds.Contains(item.LotId)
                && (item.ExpiryDate == null || item.ExpiryDate >= today))
            .Select(item => new { item.LotId, item.ProductId })
            .ToDictionaryAsync(item => item.LotId, item => item.ProductId, cancellationToken);
        if (allocations.Any(item => !validLots.TryGetValue(item.Detail.LotId, out var productId)
                || productId != item.Detail.ProductId))
        {
            throw Conflict("Every external-dispatch lot must remain unexpired and belong to its product.");
        }

        var binIds = allocations.Select(item => item.Detail.BinId).Distinct().ToArray();
        var validBins = await (
            from bin in dbContext.WarehouseBins
            join shelf in dbContext.WarehouseShelves on bin.ShelfId equals shelf.ShelfId
            join rack in dbContext.WarehouseRacks on shelf.RackId equals rack.RackId
            join aisle in dbContext.WarehouseAisles on rack.AisleId equals aisle.AisleId
            join zone in dbContext.WarehouseZones on aisle.ZoneId equals zone.ZoneId
            where binIds.Contains(bin.BinId) && bin.IsActive
            select new { bin.BinId, zone.WarehouseId })
            .ToDictionaryAsync(item => item.BinId, item => item.WarehouseId, cancellationToken);
        if (binIds.Any(binId => !validBins.TryGetValue(binId, out var warehouseId)
                || warehouseId != dispatch.WarehouseId))
        {
            throw InvalidReference("Every dispatch bin must remain active in the source warehouse.");
        }

        var requiredByBalance = allocations.GroupBy(item => (item.Detail.LotId, item.Detail.BinId))
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => ToBaseQuantity(item.Detail.PlannedQuantity, item.ConversionToBase)));
        var reservedLotIds = requiredByBalance.Keys.Select(key => key.LotId).Distinct().ToArray();
        var balanceRows = await dbContext.InventoryBalances
            .Where(item => reservedLotIds.Contains(item.LotId)
                && binIds.Contains(item.BinId))
            .ToListAsync(cancellationToken);
        var balances = balanceRows.ToDictionary(item => (item.LotId, item.BinId));
        foreach (var required in requiredByBalance)
        {
            if (!balances.TryGetValue(required.Key, out var balance)
                || balance.QuantityOnHand - balance.QuantityReserved < required.Value)
            {
                throw Conflict("The selected dispatch allocations exceed available on-hand stock.");
            }
        }

        var now = DateTime.UtcNow;
        foreach (var required in requiredByBalance)
        {
            var balance = balances[required.Key];
            balance.QuantityReserved += required.Value;
            balance.UpdatedAt = now;
        }

        dispatch.Status = Picking;
        dbContext.AuditLogs.Add(CreateAuditLog(
            startedByEmployeeId,
            "ExternalDispatchStockReserved",
            id,
            new { Status = Approved },
            new { Status = Picking, ReservationCount = requiredByBalance.Count },
            now));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetDispatchAsync(id, cancellationToken);
    }

    public async Task<ExternalDispatchResponse> SaveQualityInspectionAsync(
        long id,
        SaveExternalDispatchQualityInspectionRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var dispatch = await GetTrackedDispatchAsync(id, cancellationToken);
        if (dispatch.Status != Picking)
        {
            throw Conflict("External-dispatch quality inspection is only available while items are being picked.");
        }

        await EnsureActiveEmployeeAsync(request.InspectorEmployeeId, cancellationToken);
        if (request.Checks is null || request.Checks.Count == 0)
        {
            throw InvalidInput("At least one quality check is required.");
        }
        var inspectionNote = NormalizeOptional(request.Note);
        if (inspectionNote?.Length > 500)
        {
            throw InvalidInput("The quality inspection note cannot exceed 500 characters.");
        }

        var inspectionDetails = await dbContext.ExternalDispatchDetails
            .Where(item => item.ExternalDispatchId == id)
            .ToListAsync(cancellationToken);
        var detailIds = inspectionDetails.Select(item => item.ExternalDispatchDetailId).ToArray();
        var checks = request.Checks.Select(item => item with
        {
            CheckName = item.CheckName?.Trim() ?? string.Empty,
            Result = item.Result?.Trim() ?? string.Empty,
            Note = NormalizeOptional(item.Note)
        }).ToArray();
        if (detailIds.Length == 0
            || checks.Any(item => !detailIds.Contains(item.ExternalDispatchDetailId)
                || item.CheckName.Length == 0
                || item.CheckName.Length > 120
                || item.Note?.Length > 300
                || item.QcPassedQuantity < 0
                || item.QcPassedQuantity > 999_999_999_999_999.999m
                || item.QcPassedQuantity != decimal.Round(item.QcPassedQuantity, 3)
                || item.Result is not ("Pass" or "Fail" or "Pending" or "NotApplicable"))
            || detailIds.Any(detailId => !checks.Any(item => item.ExternalDispatchDetailId == detailId))
            || checks.GroupBy(item => (
                    item.ExternalDispatchDetailId,
                    CheckName: item.CheckName.ToUpperInvariant()))
                .Any(group => group.Count() > 1))
        {
            throw InvalidInput("Provide valid quality checks for every external-dispatch detail exactly once per check name.");
        }
        var plannedByDetail = inspectionDetails.ToDictionary(
            item => item.ExternalDispatchDetailId,
            item => item.PlannedQuantity);
        if (checks.Any(item =>
                item.QcPassedQuantity > plannedByDetail[item.ExternalDispatchDetailId]
                || (item.Result == "Pass" && item.QcPassedQuantity <= 0)
                || (item.Result != "Pass" && item.QcPassedQuantity != 0)))
        {
            throw InvalidInput("QC-passed quantity must be positive and within planned quantity for passing checks, and zero otherwise.");
        }

        var now = DateTime.UtcNow;
        var inspection = new ExternalDispatchQualityInspection
        {
            InspectionNumber = GenerateNumber("XQI"),
            ExternalDispatchId = id,
            InspectedAt = now,
            InspectorEmployeeId = request.InspectorEmployeeId,
            Result = GetInspectionResult(checks),
            Note = inspectionNote
        };
        dbContext.ExternalDispatchQualityInspections.Add(inspection);
        await dbContext.SaveChangesAsync(cancellationToken);
        foreach (var check in checks)
        {
            dbContext.ExternalDispatchQualityInspectionDetails.Add(new ExternalDispatchQualityInspectionDetail
            {
                ExternalDispatchQualityInspectionId = inspection.ExternalDispatchQualityInspectionId,
                ExternalDispatchDetailId = check.ExternalDispatchDetailId,
                CheckName = check.CheckName,
                Result = check.Result,
                QcPassedQuantity = check.QcPassedQuantity,
                Note = check.Note
            });
        }
        foreach (var detail in inspectionDetails)
        {
            var lineChecks = checks.Where(item =>
                item.ExternalDispatchDetailId == detail.ExternalDispatchDetailId).ToArray();
            detail.QcPassedQuantity = lineChecks.All(item => item.Result == "Pass")
                ? lineChecks.Min(item => item.QcPassedQuantity)
                : 0;
        }

        dbContext.AuditLogs.Add(CreateAuditLog(
            request.InspectorEmployeeId,
            "ExternalDispatchQualityInspected",
            id,
            null,
            new { inspection.InspectionNumber, inspection.Result, inspection.InspectedAt },
            now));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetDispatchAsync(id, cancellationToken);
    }

    public async Task<ExternalDispatchResponse> ShipDispatchAsync(
        long id,
        ShipExternalDispatchRequest request,
        int? shippedByEmployeeId,
        CancellationToken cancellationToken)
    {
        ValidateShipmentRequest(request);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var dispatch = await GetTrackedDispatchAsync(id, cancellationToken);
        if (dispatch.Status != Picking)
        {
            throw Conflict("Only an external dispatch in picking status can be shipped.");
        }

        await EnsureActiveEmployeeAsync(shippedByEmployeeId, cancellationToken);
        var inspection = await dbContext.ExternalDispatchQualityInspections
            .Where(item => item.ExternalDispatchId == id)
            .OrderByDescending(item => item.InspectedAt)
            .ThenByDescending(item => item.ExternalDispatchQualityInspectionId)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw Conflict("A quality inspection is required before external dispatch.");

        var details = await (
            from detail in dbContext.ExternalDispatchDetails
            join unit in dbContext.ProductUnits
                on new { detail.ProductId, detail.UnitId } equals new { unit.ProductId, unit.UnitId }
            where detail.ExternalDispatchId == id
            select new { Detail = detail, unit.ConversionToBase })
            .ToListAsync(cancellationToken);
        var checkResults = await dbContext.ExternalDispatchQualityInspectionDetails.AsNoTracking()
            .Where(item => item.ExternalDispatchQualityInspectionId == inspection.ExternalDispatchQualityInspectionId)
            .ToListAsync(cancellationToken);
        var checksByDetail = checkResults.GroupBy(item => item.ExternalDispatchDetailId)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var storedDetailIds = details.Select(item => item.Detail.ExternalDispatchDetailId).ToHashSet();
        if (details.Count == 0
            || details.Count != request.Lines.Count
            || request.Lines.Any(item => !storedDetailIds.Contains(item.ExternalDispatchDetailId))
            || details.Any(item => !checksByDetail.TryGetValue(item.Detail.ExternalDispatchDetailId, out var checks)
                || checks.Length == 0))
        {
            throw Conflict("A current quality check and one shipment quantity are required for every external-dispatch line.");
        }

        var shipmentByDetail = request.Lines.ToDictionary(item => item.ExternalDispatchDetailId);
        if (details.Any(item =>
                shipmentByDetail[item.Detail.ExternalDispatchDetailId].ActualShippedQuantity > item.Detail.PlannedQuantity))
        {
            throw InvalidInput("Actual shipped quantity cannot exceed planned quantity for its dispatch line.");
        }

        var alreadyShipped = details.Any(item => item.Detail.ActualShippedQuantity.HasValue);
        if (alreadyShipped)
        {
            throw Conflict("Actual shipment quantities have already been posted for this dispatch.");
        }

        var positiveShipments = details.Where(item =>
            shipmentByDetail[item.Detail.ExternalDispatchDetailId].ActualShippedQuantity > 0).ToArray();
        if (positiveShipments.Length == 0
            || positiveShipments.Any(item =>
                shipmentByDetail[item.Detail.ExternalDispatchDetailId].ActualShippedQuantity
                    > (item.Detail.QcPassedQuantity ?? 0)
                || !item.Detail.QcPassedQuantity.HasValue
                || item.Detail.QcPassedQuantity.Value <= 0
                || !checksByDetail[item.Detail.ExternalDispatchDetailId].All(check => check.Result == "Pass")))
        {
            throw Conflict("At least one line must ship, and every shipped line must pass all checks in the latest inspection.");
        }

        var now = DateTime.UtcNow;
        foreach (var item in details)
        {
            var actualQuantity = shipmentByDetail[item.Detail.ExternalDispatchDetailId].ActualShippedQuantity;
            var reservedQuantity = ToBaseQuantity(item.Detail.PlannedQuantity, item.ConversionToBase);
            var actualBaseQuantity = actualQuantity == 0
                ? 0
                : ToBaseQuantity(actualQuantity, item.ConversionToBase);
            var balance = await dbContext.InventoryBalances.SingleOrDefaultAsync(
                row => row.LotId == item.Detail.LotId && row.BinId == item.Detail.BinId,
                cancellationToken)
                ?? throw Conflict("A reserved inventory balance is missing.");
            if (balance.QuantityOnHand < actualBaseQuantity
                || balance.QuantityReserved < reservedQuantity)
            {
                throw Conflict("A reserved inventory balance is insufficient to ship the external dispatch.");
            }

            balance.QuantityOnHand -= actualBaseQuantity;
            balance.QuantityReserved -= reservedQuantity;
            balance.UpdatedAt = now;
            item.Detail.ActualShippedQuantity = actualQuantity;
            if (actualBaseQuantity > 0)
            {
                dbContext.InventoryTransactions.Add(new InventoryTransaction
                {
                    LotId = item.Detail.LotId,
                    WarehouseId = dispatch.WarehouseId,
                    BinId = item.Detail.BinId,
                    TransactionType = "Issue",
                    QuantityChange = -actualBaseQuantity,
                    ReferenceType = "ExternalDispatchDetail",
                    ReferenceId = item.Detail.ExternalDispatchDetailId,
                    OccurredAt = now,
                    CreatedByEmployeeId = shippedByEmployeeId,
                    Note = dispatch.DispatchNumber
                });
            }
        }

        dispatch.Status = Shipped;
        dispatch.ShippedAt = now;
        dispatch.ShippedByEmployeeId = shippedByEmployeeId;
        dbContext.AuditLogs.Add(CreateAuditLog(
            shippedByEmployeeId,
            "ExternalDispatchShipped",
            id,
            new { Status = Picking },
            new
            {
                Status = Shipped,
                dispatch.ShippedAt,
                Lines = details.Select(item => new
                {
                    item.Detail.ExternalDispatchDetailId,
                    item.Detail.PlannedQuantity,
                    item.Detail.QcPassedQuantity,
                    item.Detail.ActualShippedQuantity
                })
            },
            now));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetDispatchAsync(id, cancellationToken);
    }

    public async Task<ExternalDispatchResponse> MarkDeliveredAsync(
        long id,
        int? deliveredByEmployeeId,
        CancellationToken cancellationToken)
    {
        var dispatch = await GetTrackedDispatchAsync(id, cancellationToken);
        if (dispatch.Status != Shipped)
        {
            throw Conflict("Only a shipped external dispatch can be marked delivered.");
        }

        await EnsureActiveEmployeeAsync(deliveredByEmployeeId, cancellationToken);
        var now = DateTime.UtcNow;
        dispatch.Status = Delivered;
        dispatch.DeliveredAt = now;
        dispatch.DeliveredByEmployeeId = deliveredByEmployeeId;
        dbContext.AuditLogs.Add(CreateAuditLog(
            deliveredByEmployeeId,
            "ExternalDispatchDelivered",
            id,
            new { Status = Shipped },
            new { Status = Delivered, dispatch.DeliveredAt },
            now));
        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetDispatchAsync(id, cancellationToken);
    }

    public async Task<ExternalDispatchResponse> CancelDispatchAsync(
        long id,
        int? cancelledByEmployeeId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var dispatch = await GetTrackedDispatchAsync(id, cancellationToken);
        if (dispatch.Status is not (Draft or Approved or Picking))
        {
            throw Conflict("Only an unshipped external dispatch can be cancelled.");
        }

        await EnsureActiveEmployeeAsync(cancelledByEmployeeId, cancellationToken);
        var previousStatus = dispatch.Status;
        if (previousStatus == Picking)
        {
            var allocations = await (
                from detail in dbContext.ExternalDispatchDetails
                join unit in dbContext.ProductUnits
                    on new { detail.ProductId, detail.UnitId } equals new { unit.ProductId, unit.UnitId }
                where detail.ExternalDispatchId == id
                select new { Detail = detail, unit.ConversionToBase })
                .ToListAsync(cancellationToken);
            foreach (var item in allocations)
            {
                var quantity = ToBaseQuantity(item.Detail.PlannedQuantity, item.ConversionToBase);
                var balance = await dbContext.InventoryBalances.SingleOrDefaultAsync(
                    row => row.LotId == item.Detail.LotId && row.BinId == item.Detail.BinId,
                    cancellationToken)
                    ?? throw Conflict("A reserved inventory balance is missing.");
                if (balance.QuantityReserved < quantity)
                {
                    throw Conflict("A reserved balance is insufficient to cancel the external dispatch.");
                }

                balance.QuantityReserved -= quantity;
                balance.UpdatedAt = DateTime.UtcNow;
            }
        }

        dispatch.Status = Cancelled;
        dbContext.AuditLogs.Add(CreateAuditLog(
            cancelledByEmployeeId,
            "ExternalDispatchCancelled",
            id,
            new { Status = previousStatus },
            new { Status = Cancelled },
            DateTime.UtcNow));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetDispatchAsync(id, cancellationToken);
    }

    private async Task<ExternalDispatch> GetTrackedDispatchAsync(long id, CancellationToken cancellationToken)
    {
        return await dbContext.ExternalDispatches.SingleOrDefaultAsync(
                item => item.ExternalDispatchId == id,
                cancellationToken)
            ?? throw NotFound("The external dispatch was not found.");
    }

    private async Task EnsureActiveEmployeeAsync(int? employeeId, CancellationToken cancellationToken)
    {
        if (employeeId.HasValue
            && !await dbContext.Employees.AnyAsync(
                item => item.EmployeeId == employeeId && item.IsActive,
                cancellationToken))
        {
            throw InvalidReference("Select an active employee.");
        }
    }

    private static void ValidateCreateRequest(CreateExternalDispatchRequest request)
    {
        if (request.WarehouseId <= 0
            || string.IsNullOrWhiteSpace(request.RecipientName)
            || request.RecipientName.Trim().Length > 120
            || string.IsNullOrWhiteSpace(request.RecipientAddress)
            || request.RecipientAddress.Trim().Length > 300
            || string.IsNullOrWhiteSpace(request.Reason)
            || request.Reason.Trim().Length > 500
            || request.Lines is null
            || request.Lines.Count is < 1 or > 200
            || request.Lines.Any(item => item.ProductId <= 0
                || item.UnitId <= 0
                || item.LotId <= 0
                || item.BinId <= 0
                || item.PlannedQuantity <= 0
                || item.PlannedQuantity > 999_999_999_999_999.999m
                || item.PlannedQuantity != decimal.Round(item.PlannedQuantity, 3)))
        {
            throw InvalidInput("Provide a source warehouse, recipient, address, reason, and valid positive dispatch lines.");
        }
    }

    private static void ValidateShipmentRequest(ShipExternalDispatchRequest request)
    {
        if (request.Lines is null
            || request.Lines.Count is < 1 or > 200
            || request.Lines.Any(item => item.ExternalDispatchDetailId <= 0
                || item.ActualShippedQuantity < 0
                || item.ActualShippedQuantity > 999_999_999_999_999.999m
                || item.ActualShippedQuantity != decimal.Round(item.ActualShippedQuantity, 3))
            || request.Lines.Select(item => item.ExternalDispatchDetailId).Distinct().Count()
                != request.Lines.Count)
        {
            throw InvalidInput("Provide one non-negative actual shipped quantity with at most three decimals for each dispatch line.");
        }
    }

    private static decimal ToBaseQuantity(decimal quantity, decimal conversionToBase)
    {
        if (conversionToBase <= 0 || quantity > 999_999_999_999_999.999m / conversionToBase)
        {
            throw InvalidInput("The converted inventory quantity exceeds supported precision.");
        }

        var converted = decimal.Round(quantity * conversionToBase, 3, MidpointRounding.ToZero);
        if (converted <= 0)
        {
            throw InvalidInput("The converted inventory quantity must be positive at inventory precision.");
        }

        return converted;
    }

    private static string GetInspectionResult(
        IReadOnlyCollection<SaveExternalDispatchQualityCheckRequest> checks)
    {
        if (checks.Any(item => item.Result == "Fail"))
        {
            return "Failed";
        }

        if (checks.Any(item => item.Result == "Pending"))
        {
            return "Pending";
        }

        return checks.All(item => item.Result == "NotApplicable")
            ? "Conditional"
            : "Passed";
    }

    private static bool IsStatus(string status) =>
        status is Draft or Approved or Picking or Shipped or Delivered or Cancelled;

    private static string GenerateNumber(string prefix = "XD") =>
        string.Concat(
            prefix,
            "-",
            DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture),
            "-",
            Guid.NewGuid().ToString("N")[..8].ToUpperInvariant());

    private static string? NormalizeOptional(string? value)
    {
        var normalized = value?.Trim();
        return string.IsNullOrEmpty(normalized) ? null : normalized;
    }

    private AuditLog CreateAuditLog(
        int? employeeId,
        string actionName,
        long entityId,
        object? oldValues,
        object? newValues,
        DateTime createdAt) =>
        new()
        {
            EmployeeId = employeeId,
            ActionName = actionName,
            EntityName = "ExternalDispatch",
            EntityId = entityId.ToString(CultureInfo.InvariantCulture),
            OldValues = oldValues is null ? null : JsonSerializer.Serialize(oldValues),
            NewValues = newValues is null ? null : JsonSerializer.Serialize(newValues),
            CreatedAt = createdAt
        };

    private static ExternalDispatchOperationException NotFound(string message) =>
        new(StatusCodes.Status404NotFound, "Not found", message);

    private static ExternalDispatchOperationException Conflict(string message) =>
        new(StatusCodes.Status409Conflict, "Conflict", message);

    private static ExternalDispatchOperationException InvalidInput(string message) =>
        new(StatusCodes.Status400BadRequest, "Invalid request", message);

    private static ExternalDispatchOperationException InvalidReference(string message) =>
        new(StatusCodes.Status422UnprocessableEntity, "Invalid reference", message);
}
