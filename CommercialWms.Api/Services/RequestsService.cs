using System.Data;
using System.Security.Claims;
using CommercialWms.Api.Contracts.Requests;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Services;

public sealed class RequestsService(CommercialWmsDbContext dbContext) : IRequestsService
{
    private const int MaximumLines = 100;

    public async Task<IReadOnlyList<RequestListItemResponse>> GetRequestsAsync(
        ClaimsPrincipal actor,
        string? status,
        CancellationToken cancellationToken)
    {
        var query = dbContext.WmsRequests.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!WmsRequestStatuses.IsValid(status))
            {
                throw Invalid("The request status filter is invalid.");
            }
            query = query.Where(item => item.Status == status);
        }

        if (!IsAdmin(actor))
        {
            var userId = GetUserId(actor);
            var warehouseIds = GetWarehouseIds(actor);
            query = query.Where(item =>
                item.RequesterUserId == userId
                || (item.RequesterWarehouseId.HasValue && warehouseIds.Contains(item.RequesterWarehouseId.Value))
                || (item.SourceWarehouseId.HasValue && warehouseIds.Contains(item.SourceWarehouseId.Value))
                || (item.DestinationWarehouseId.HasValue && warehouseIds.Contains(item.DestinationWarehouseId.Value)));
        }

        var requests = await query
            .OrderByDescending(item => item.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);
        if (requests.Count == 0)
        {
            return [];
        }

        var userIds = requests.Select(item => item.RequesterUserId).Distinct().ToArray();
        var warehouseIdsForDisplay = requests
            .SelectMany(item => new[] { item.RequesterWarehouseId, item.SourceWarehouseId, item.DestinationWarehouseId })
            .Where(item => item.HasValue)
            .Select(item => item!.Value)
            .Distinct()
            .ToArray();
        var requestIds = requests.Select(item => item.RequestId).ToArray();
        var userNames = await dbContext.ApplicationUsers.AsNoTracking()
            .Where(item => userIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.UserName ?? string.Empty, cancellationToken);
        var warehouseCodes = await dbContext.Warehouses.AsNoTracking()
            .Where(item => warehouseIdsForDisplay.Contains(item.WarehouseId))
            .ToDictionaryAsync(item => item.WarehouseId, item => item.WarehouseCode, cancellationToken);
        var lineCounts = await dbContext.WmsRequestLines.AsNoTracking()
            .Where(item => requestIds.Contains(item.RequestId))
            .GroupBy(item => item.RequestId)
            .Select(group => new { RequestId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.RequestId, item => item.Count, cancellationToken);

        return requests.Select(item => ToListItem(
            item,
            userNames.GetValueOrDefault(item.RequesterUserId, string.Empty),
            warehouseCodes,
            lineCounts.GetValueOrDefault(item.RequestId)))
            .ToArray();
    }

    public async Task<RequestDetailResponse> GetRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        CancellationToken cancellationToken)
    {
        var request = await FindRequestAsync(requestId, cancellationToken);
        EnsureCanView(actor, request);
        return await ToDetailAsync(request, cancellationToken);
    }

    public async Task<RequestDetailResponse> CreateRequestAsync(
        ClaimsPrincipal actor,
        RequestCreateRequest request,
        CancellationToken cancellationToken)
    {
        if (!WmsRequestTypes.IsValid(request.RequestType))
        {
            throw Invalid("The request type is invalid.");
        }
        if (request.Lines is null || request.Lines.Count is 0 or > MaximumLines)
        {
            throw Invalid($"A request must contain between 1 and {MaximumLines} lines.");
        }

        var userId = GetUserId(actor);
        var admin = IsAdmin(actor);
        if (!admin && request.RequestType is not (WmsRequestTypes.Inbound or WmsRequestTypes.Outbound))
        {
            throw Forbidden("Only an administrator can create this request type.");
        }

        var requesterWarehouseId = request.RequesterWarehouseId;
        var sourceWarehouseId = request.SourceWarehouseId;
        var destinationWarehouseId = request.DestinationWarehouseId;
        if (!admin)
        {
            if (!requesterWarehouseId.HasValue || !HasWarehouseRole(actor, requesterWarehouseId.Value))
            {
                throw Forbidden("The requester must be assigned to the selected warehouse.");
            }

            var requesterWarehouse = await FindActiveWarehouseAsync(requesterWarehouseId.Value, cancellationToken);
            if (requesterWarehouse.WarehouseType != WarehouseTypes.Branch)
            {
                throw Invalid("Branch requests must originate from a branch warehouse.");
            }

            if (request.RequestType == WmsRequestTypes.Inbound)
            {
                sourceWarehouseId = null;
                destinationWarehouseId = requesterWarehouseId;
            }
            else
            {
                sourceWarehouseId = requesterWarehouseId;
                destinationWarehouseId = null;
            }
        }

        if (request.RequestType == WmsRequestTypes.Transfer
            && (!sourceWarehouseId.HasValue
                || !destinationWarehouseId.HasValue
                || sourceWarehouseId == destinationWarehouseId))
        {
            throw Invalid("A transfer request requires different source and destination warehouses.");
        }
        if (request.RequestType == WmsRequestTypes.Inbound && !destinationWarehouseId.HasValue)
        {
            throw Invalid("An inbound request requires a destination warehouse.");
        }
        if (request.RequestType == WmsRequestTypes.Outbound && !sourceWarehouseId.HasValue)
        {
            throw Invalid("An outbound request requires a source warehouse.");
        }
        if ((request.RequestType is WmsRequestTypes.StockCount
                or WmsRequestTypes.Disposal
                or WmsRequestTypes.Discrepancy)
            && !sourceWarehouseId.HasValue)
        {
            throw Invalid("This request type requires a warehouse.");
        }
        if (sourceWarehouseId.HasValue
            && destinationWarehouseId.HasValue
            && sourceWarehouseId == destinationWarehouseId)
        {
            throw Invalid("Source and destination warehouses must differ.");
        }
        if (sourceWarehouseId.HasValue)
        {
            var source = await FindActiveWarehouseAsync(sourceWarehouseId.Value, cancellationToken);
            if ((request.RequestType is WmsRequestTypes.Inbound or WmsRequestTypes.Outbound or WmsRequestTypes.Transfer)
                && source.WarehouseType is not (WarehouseTypes.Central or WarehouseTypes.Branch))
            {
                throw Invalid("Stock requests can only use classified central or branch warehouses.");
            }
        }
        if (destinationWarehouseId.HasValue)
        {
            var destination = await FindActiveWarehouseAsync(destinationWarehouseId.Value, cancellationToken);
            if ((request.RequestType is WmsRequestTypes.Inbound or WmsRequestTypes.Transfer)
                && destination.WarehouseType is not (WarehouseTypes.Central or WarehouseTypes.Branch))
            {
                throw Invalid("Stock requests can only use classified central or branch warehouses.");
            }
        }
        if (requesterWarehouseId.HasValue)
        {
            await FindActiveWarehouseAsync(requesterWarehouseId.Value, cancellationToken);
        }

        WmsRequest? originalRequest = null;
        if (request.OriginalRequestId.HasValue)
        {
            originalRequest = await FindRequestAsync(request.OriginalRequestId.Value, cancellationToken);
            EnsureCanView(actor, originalRequest);
            if (originalRequest.RequestType != request.RequestType)
            {
                throw Invalid("A child request must have the same type as its original request.");
            }
            if (request.Lines.Any(line => !line.OriginalRequestLineId.HasValue)
                || request.Lines.Select(line => line.OriginalRequestLineId).Distinct().Count() != request.Lines.Count)
            {
                throw Invalid("Each child request line must reference a distinct original request line.");
            }
            await ValidateOriginalLinesAsync(
                request.Lines,
                originalRequest.RequestId,
                cancellationToken);
        }
        else if (request.Lines.Any(line => line.OriginalRequestLineId.HasValue))
        {
            throw Invalid("An original request line can only be set for a child request.");
        }

        await ValidateLinesAsync(request.Lines, cancellationToken);
        var now = DateTime.UtcNow;
        var entity = new WmsRequest
        {
            RequestNumber = $"REQ-{now:yyyyMMdd}-{Guid.NewGuid():N}"[..21].ToUpperInvariant(),
            RequestType = request.RequestType,
            Status = WmsRequestStatuses.Draft,
            RequesterUserId = userId,
            RequesterEmployeeId = GetEmployeeId(actor),
            RequesterWarehouseId = requesterWarehouseId,
            SourceWarehouseId = sourceWarehouseId,
            DestinationWarehouseId = destinationWarehouseId,
            OriginalRequestId = request.OriginalRequestId,
            OriginalRequestIdKey = request.OriginalRequestId ?? 0,
            Reason = request.Reason.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.WmsRequests.Add(entity);
        foreach (var line in request.Lines)
        {
            dbContext.WmsRequestLines.Add(new WmsRequestLine
            {
                Request = entity,
                OriginalRequestId = request.OriginalRequestId,
                OriginalRequestIdKey = request.OriginalRequestId ?? 0,
                OriginalRequestLineId = line.OriginalRequestLineId,
                LineageKind = request.OriginalRequestId.HasValue
                    ? WmsRequestLineageKinds.Request
                    : WmsRequestLineageKinds.Root,
                ProductId = line.ProductId,
                UnitId = line.UnitId,
                Quantity = line.Quantity,
                Notes = Normalize(line.Notes)
            });
        }
        AddHistory(entity, actor, "Created", null, WmsRequestStatuses.Draft, request.Reason.Trim());
        await dbContext.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(entity, cancellationToken);
    }

    public async Task<RequestDetailResponse> SubmitRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestDecisionRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await FindRequestAsync(requestId, cancellationToken);
        EnsureOwnerOrAdmin(actor, entity);
        EnsureStatus(entity, WmsRequestStatuses.Draft);
        var previousStatus = entity.Status;
        entity.Status = WmsRequestStatuses.Pending;
        entity.UpdatedAt = DateTime.UtcNow;
        AddHistory(entity, actor, "Submitted", previousStatus, entity.Status, Normalize(request.Comment));

        await AddAdminNotificationsAsync(
            "Yêu cầu mới",
            $"Yêu cầu {entity.RequestNumber} đang chờ xử lý.",
            entity,
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(entity, cancellationToken);
    }

    public async Task<RequestDetailResponse> ApproveRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestApprovalRequest request,
        CancellationToken cancellationToken)
    {
        EnsureAdmin(actor);
        var entity = await FindRequestAsync(requestId, cancellationToken);
        EnsureStatus(entity, WmsRequestStatuses.Pending);
        if (entity.RequestType == WmsRequestTypes.Transfer)
        {
            if (!request.SourceWarehouseId.HasValue
                || request.SourceWarehouseId.Value == entity.DestinationWarehouseId)
            {
                throw Invalid("Approval of a transfer requires a different source warehouse.");
            }
            var source = await FindActiveWarehouseAsync(request.SourceWarehouseId.Value, cancellationToken);
            if (source.WarehouseType is not (WarehouseTypes.Central or WarehouseTypes.Branch))
            {
                throw Invalid("Transfers can only source stock from a central or branch warehouse.");
            }
            entity.SourceWarehouseId = source.WarehouseId;
        }
        else if (entity.RequestType == WmsRequestTypes.Inbound)
        {
            if (!request.SourceWarehouseId.HasValue
                || request.SourceWarehouseId.Value == entity.DestinationWarehouseId)
            {
                throw Invalid("Approval of an inbound request requires a different source warehouse.");
            }
            var source = await FindActiveWarehouseAsync(request.SourceWarehouseId.Value, cancellationToken);
            if (source.WarehouseType is not (WarehouseTypes.Central or WarehouseTypes.Branch))
            {
                throw Invalid("Inbound requests can only source stock from a central or branch warehouse.");
            }
            entity.SourceWarehouseId = request.SourceWarehouseId;
        }
        else if (request.SourceWarehouseId.HasValue)
        {
            throw Invalid("A source warehouse can only be selected while approving an inbound or transfer request.");
        }

        var previousStatus = entity.Status;
        entity.Status = WmsRequestStatuses.Approved;
        entity.ApprovedByUserId = GetUserId(actor);
        entity.ApprovedAt = DateTime.UtcNow;
        entity.UpdatedAt = entity.ApprovedAt.Value;
        AddHistory(
            entity,
            actor,
            "Approved",
            previousStatus,
            entity.Status,
            Normalize(request.Comment),
            entity.RequestType == WmsRequestTypes.Transfer ? entity.SourceWarehouseId : null,
            entity.RequestType == WmsRequestTypes.Transfer ? entity.SourceAssignmentVersion : null);
        if (entity.RequestType == WmsRequestTypes.Transfer && entity.SourceWarehouseId.HasValue)
        {
            await AddWarehouseNotificationAsync(
                entity.SourceWarehouseId.Value,
                "Điều chuyển cần xác nhận",
                $"Yêu cầu {entity.RequestNumber} đã được Admin duyệt và đang chờ kho nguồn phản hồi.",
                entity,
                cancellationToken);
        }
        AddUserNotification(
            entity.RequesterUserId,
            "Yêu cầu đã được duyệt",
            $"Yêu cầu {entity.RequestNumber} đã được duyệt. Tồn kho chưa thay đổi.",
            entity);
        await dbContext.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(entity, cancellationToken);
    }

    public async Task<RequestDetailResponse> RejectRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestRejectionRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await FindRequestAsync(requestId, cancellationToken);
        if (entity.Status is not (WmsRequestStatuses.Pending or WmsRequestStatuses.Approved))
        {
            throw Invalid("Only a pending or approved request can be rejected.");
        }
        var admin = IsAdmin(actor);
        if (!admin)
        {
            throw Forbidden("Only an administrator can reject a request. Source warehouses must use the source response action.");
        }

        var previousStatus = entity.Status;
        entity.Status = WmsRequestStatuses.Rejected;
        entity.RejectedByUserId = GetUserId(actor);
        entity.RejectedAt = DateTime.UtcNow;
        entity.UpdatedAt = entity.RejectedAt.Value;
        AddHistory(entity, actor, "Rejected", previousStatus, entity.Status, request.Reason.Trim());
        AddUserNotification(
            entity.RequesterUserId,
            "Yêu cầu bị từ chối",
            $"Yêu cầu {entity.RequestNumber} bị từ chối: {request.Reason.Trim()}",
            entity);

        await dbContext.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(entity, cancellationToken);
    }

    public async Task<RequestDetailResponse> RespondToTransferAsync(
        ClaimsPrincipal actor,
        long requestId,
        bool accept,
        string? reason,
        CancellationToken cancellationToken)
    {
        var entity = await FindRequestAsync(requestId, cancellationToken);
        EnsureStatus(entity, WmsRequestStatuses.Approved);
        if (entity.RequestType != WmsRequestTypes.Transfer || !entity.SourceWarehouseId.HasValue)
        {
            throw Invalid("Only an approved transfer can receive a source warehouse response.");
        }
        if (!HasWarehouseRole(actor, entity.SourceWarehouseId.Value, WarehouseAssignmentRoles.Manager))
        {
            throw Forbidden("Only the assigned manager of the source warehouse can respond.");
        }
        var sourceAlreadyResponded = await dbContext.WmsRequestHistory.AnyAsync(
            item => item.RequestId == entity.RequestId
                && item.SourceAssignmentVersion == entity.SourceAssignmentVersion
                && (item.ActionName == "SourceAccepted" || item.ActionName == "SourceRejected"),
            cancellationToken);
        if (sourceAlreadyResponded)
        {
            throw new RequestOperationException(
                StatusCodes.Status409Conflict,
                "Source response already recorded",
                "The current source warehouse has already responded to this request.");
        }
        if (!accept && string.IsNullOrWhiteSpace(reason))
        {
            throw Invalid("A rejection reason is required.");
        }

        entity.UpdatedAt = DateTime.UtcNow;
        var comment = accept ? Normalize(reason) : reason!.Trim();
        AddHistory(
            entity,
            actor,
            accept ? "SourceAccepted" : "SourceRejected",
            entity.Status,
            entity.Status,
            comment,
            entity.SourceWarehouseId,
            entity.SourceAssignmentVersion);
        await AddAdminNotificationsAsync(
            accept ? "Kho nguồn đã chấp nhận" : "Kho nguồn từ chối điều chuyển",
            accept
                ? $"Kho nguồn đã chấp nhận yêu cầu {entity.RequestNumber}; chưa có hàng hóa được xuất."
                : $"Yêu cầu {entity.RequestNumber} bị từ chối: {comment}",
            entity,
            cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsSqlError(exception, 2601, 2627))
        {
            throw Conflict("A source response has already been recorded for this assignment.");
        }
        return await ToDetailAsync(entity, cancellationToken);
    }

    public async Task<RequestDetailResponse> ChangeTransferSourceAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestTransferSourceUpdateRequest request,
        CancellationToken cancellationToken)
    {
        EnsureAdmin(actor);
        var entity = await FindRequestAsync(requestId, cancellationToken);
        if (entity.RequestType != WmsRequestTypes.Transfer || entity.Status != WmsRequestStatuses.Approved)
        {
            throw Invalid("Only an approved transfer request can be reassigned to another source warehouse.");
        }
        var latestSourceResponse = await dbContext.WmsRequestHistory
            .AsNoTracking()
            .Where(item => item.RequestId == entity.RequestId
                && item.SourceAssignmentVersion == entity.SourceAssignmentVersion
                && item.WarehouseId == entity.SourceWarehouseId
                && (item.ActionName == "SourceAccepted" || item.ActionName == "SourceRejected"))
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => item.ActionName)
            .FirstOrDefaultAsync(cancellationToken);
        if (latestSourceResponse != "SourceRejected")
        {
            throw Invalid("The current source warehouse must reject the transfer before reassignment.");
        }
        var source = await FindActiveWarehouseAsync(request.SourceWarehouseId, cancellationToken);
        if (source.WarehouseId == entity.DestinationWarehouseId)
        {
            throw Invalid("The source and destination warehouses must differ.");
        }
        if (source.WarehouseType is not (WarehouseTypes.Central or WarehouseTypes.Branch))
        {
            throw Invalid("The source warehouse must be classified as central or branch.");
        }

        entity.SourceWarehouseId = source.WarehouseId;
        entity.SourceAssignmentVersion = checked(entity.SourceAssignmentVersion + 1);
        entity.UpdatedAt = DateTime.UtcNow;
        AddHistory(
            entity,
            actor,
            "SourceChanged",
            WmsRequestStatuses.Approved,
            WmsRequestStatuses.Approved,
            request.Reason.Trim(),
            source.WarehouseId,
            entity.SourceAssignmentVersion);
        await AddWarehouseNotificationAsync(
            source.WarehouseId,
            "Điều chuyển cần xác nhận",
            $"Yêu cầu {entity.RequestNumber} được đề nghị chuyển từ kho của bạn.",
            entity,
            cancellationToken);
        AddUserNotification(
            entity.RequesterUserId,
            "Kho điều chuyển đã thay đổi",
            $"Yêu cầu {entity.RequestNumber} được chuyển sang kho nguồn {source.WarehouseCode}.",
            entity);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new RequestOperationException(
                StatusCodes.Status409Conflict,
                "Source assignment changed",
                "The source assignment changed concurrently. Reload the request before retrying.");
        }
        return await ToDetailAsync(entity, cancellationToken);
    }

    public async Task<StockTransferResponse> CreateStockTransferAsync(
        ClaimsPrincipal actor,
        long requestId,
        StockTransferCreateRequest request,
        CancellationToken cancellationToken)
    {
        EnsureAdmin(actor);
        if (request.Details.Count == 0 || request.Details.Count > MaximumLines)
        {
            throw Invalid($"A stock transfer must contain between 1 and {MaximumLines} details.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var entity = await dbContext.WmsRequests.SingleOrDefaultAsync(
            item => item.RequestId == requestId,
            cancellationToken) ?? throw new RequestOperationException(
                StatusCodes.Status404NotFound,
                "Request not found",
                $"Request {requestId} was not found.");
        if (entity.RequestType != WmsRequestTypes.Transfer
            || entity.Status != WmsRequestStatuses.Approved
            || !entity.SourceWarehouseId.HasValue
            || !entity.DestinationWarehouseId.HasValue
            || !entity.ApprovedByUserId.HasValue
            || !entity.ApprovedAt.HasValue)
        {
            throw Invalid("Only an administrator-approved transfer request with assigned source and destination warehouses can create a stock transfer.");
        }

        var accepted = await dbContext.WmsRequestHistory.AnyAsync(
            item => item.RequestId == entity.RequestId
                && item.ActionName == "SourceAccepted"
                && item.WarehouseId == entity.SourceWarehouseId
                && item.SourceAssignmentVersion == entity.SourceAssignmentVersion,
            cancellationToken);
        if (!accepted)
        {
            throw Invalid("The currently assigned source warehouse must accept the request before creating a stock transfer.");
        }
        var sourceWarehouse = await FindActiveWarehouseAsync(entity.SourceWarehouseId.Value, cancellationToken);
        var destinationWarehouse = await FindActiveWarehouseAsync(entity.DestinationWarehouseId.Value, cancellationToken);
        if (sourceWarehouse.WarehouseType is not (WarehouseTypes.Central or WarehouseTypes.Branch)
            || destinationWarehouse.WarehouseType is not (WarehouseTypes.Central or WarehouseTypes.Branch))
        {
            throw Invalid("The source and destination warehouses must be classified central or branch warehouses.");
        }
        if (await dbContext.StockTransfers.AnyAsync(item => item.WmsRequestId == entity.RequestId, cancellationToken))
        {
            throw new RequestOperationException(
                StatusCodes.Status409Conflict,
                "Stock transfer already exists",
                "A stock transfer has already been created for this request.");
        }

        var requestLines = await dbContext.WmsRequestLines
            .Where(item => item.RequestId == entity.RequestId)
            .ToDictionaryAsync(item => item.RequestLineId, cancellationToken);
        if (request.Details.Any(item => item.Quantity <= 0))
        {
            throw Invalid("Each stock transfer detail quantity must be greater than zero.");
        }
        var detailsByRequestLine = request.Details
            .GroupBy(item => item.RequestLineId)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity));
        if (detailsByRequestLine.Keys.Any(requestLineId => !requestLines.ContainsKey(requestLineId)))
        {
            throw Invalid("A stock transfer detail references a request line outside the current request.");
        }
        if (detailsByRequestLine.Count != requestLines.Count
            || requestLines.Any(item =>
                !detailsByRequestLine.TryGetValue(item.Key, out var total)
                || total != item.Value.Quantity))
        {
            throw Invalid("The total detail quantity for each request line must equal that request line's quantity.");
        }

        var allBinIds = request.Details
            .SelectMany(item => new[] { item.SourceBinId, item.DestinationBinId })
            .Distinct()
            .ToArray();
        var binWarehouses = await (
            from bin in dbContext.WarehouseBins
            join shelf in dbContext.WarehouseShelves on bin.ShelfId equals shelf.ShelfId
            join rack in dbContext.WarehouseRacks on shelf.RackId equals rack.RackId
            join aisle in dbContext.WarehouseAisles on rack.AisleId equals aisle.AisleId
            join zone in dbContext.WarehouseZones on aisle.ZoneId equals zone.ZoneId
            where allBinIds.Contains(bin.BinId) && bin.IsActive
            select new { bin.BinId, zone.WarehouseId })
            .ToDictionaryAsync(item => item.BinId, item => item.WarehouseId, cancellationToken);

        var details = new List<StockTransferDetail>(request.Details.Count);
        foreach (var detail in request.Details)
        {
            if (!requestLines.TryGetValue(detail.RequestLineId, out var requestLine))
            {
                throw Invalid($"Request line {detail.RequestLineId} does not belong to request {entity.RequestNumber}.");
            }
            if (!binWarehouses.TryGetValue(detail.SourceBinId, out var sourceWarehouseId)
                || !binWarehouses.TryGetValue(detail.DestinationBinId, out var destinationWarehouseId)
                || sourceWarehouseId != entity.SourceWarehouseId
                || destinationWarehouseId != entity.DestinationWarehouseId)
            {
                throw Invalid("Each transfer detail must use active bins in the request's assigned source and destination warehouses.");
            }
            if (detail.SourceBinId == detail.DestinationBinId)
            {
                throw Invalid("Source and destination bins must be different.");
            }
            var lotProductId = await dbContext.InventoryLots
                .Where(item => item.LotId == detail.LotId)
                .Select(item => (int?)item.ProductId)
                .SingleOrDefaultAsync(cancellationToken);
            if (!lotProductId.HasValue)
            {
                throw Invalid($"Inventory lot {detail.LotId} was not found.");
            }
            if (lotProductId.Value != requestLine.ProductId)
            {
                throw Invalid("The selected inventory lot does not match the request line product.");
            }
            details.Add(new StockTransferDetail
            {
                WmsRequestId = entity.RequestId,
                WmsRequestIdKey = entity.RequestId,
                WmsRequestLineId = requestLine.RequestLineId,
                UnitId = requestLine.UnitId,
                LineageKind = StockTransferLineageKinds.Request,
                ProductId = requestLine.ProductId,
                LotId = detail.LotId,
                SourceBinId = detail.SourceBinId,
                DestinationBinId = detail.DestinationBinId,
                RequestedQuantity = detail.Quantity,
                ReceivedQuantity = 0
            });
        }

        var transfer = new StockTransfer
        {
            TransferNumber = $"TR-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..22].ToUpperInvariant(),
            WmsRequestId = entity.RequestId,
            WmsRequestIdKey = entity.RequestId,
            LineageKind = StockTransferLineageKinds.Request,
            SourceWarehouseId = entity.SourceWarehouseId.Value,
            DestinationWarehouseId = entity.DestinationWarehouseId.Value,
            RequestedAt = DateTime.UtcNow,
            Status = "Draft",
            Note = $"Created from request {entity.RequestNumber}"
        };
        dbContext.StockTransfers.Add(transfer);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            foreach (var detail in details)
            {
                detail.TransferId = transfer.TransferId;
            }
            dbContext.StockTransferDetails.AddRange(details);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsSqlError(exception, 2601, 2627))
        {
            throw Conflict("A stock transfer or request line has already been assigned.");
        }

        return new StockTransferResponse(
            transfer.TransferId,
            transfer.TransferNumber,
            entity.RequestId,
            transfer.Status,
            details.Count);
    }

    public async Task<RequestDetailResponse> StartRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestDecisionRequest request,
        CancellationToken cancellationToken)
    {
        EnsureAdmin(actor);
        var entity = await FindRequestAsync(requestId, cancellationToken);
        EnsureStatus(entity, WmsRequestStatuses.Approved);
        if (entity.RequestType == WmsRequestTypes.Transfer)
        {
            throw Invalid("Create a StockTransfer after source acceptance instead of starting a transfer request directly.");
        }
        var previousStatus = entity.Status;
        entity.Status = WmsRequestStatuses.InProgress;
        entity.AssignedToUserId = GetUserId(actor);
        entity.UpdatedAt = DateTime.UtcNow;
        AddHistory(entity, actor, "Started", previousStatus, entity.Status, Normalize(request.Comment));
        AddUserNotification(
            entity.RequesterUserId,
            "Yêu cầu đang được xử lý",
            $"Yêu cầu {entity.RequestNumber} chuyển sang xử lý. Tồn kho chưa thay đổi.",
            entity);
        await dbContext.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(entity, cancellationToken);
    }

    public async Task<RequestDetailResponse> CancelRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestDecisionRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await FindRequestAsync(requestId, cancellationToken);
        EnsureOwnerOrAdmin(actor, entity);
        if (entity.Status is not (WmsRequestStatuses.Draft or WmsRequestStatuses.Pending or WmsRequestStatuses.Approved))
        {
            throw Invalid("Only a draft, pending, or approved request can be cancelled.");
        }

        var previousStatus = entity.Status;
        entity.Status = WmsRequestStatuses.Cancelled;
        entity.UpdatedAt = DateTime.UtcNow;
        AddHistory(entity, actor, "Cancelled", previousStatus, entity.Status, Normalize(request.Comment));
        if (entity.RequesterUserId != GetUserId(actor))
        {
            AddUserNotification(
                entity.RequesterUserId,
                "Yêu cầu đã bị hủy",
                $"Yêu cầu {entity.RequestNumber} đã bị hủy.",
                entity);
        }
        else if (!IsAdmin(actor))
        {
            await AddAdminNotificationsAsync(
                "Yêu cầu đã bị hủy",
                $"Yêu cầu {entity.RequestNumber} đã bị người tạo hủy.",
                entity,
                cancellationToken);
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(entity, cancellationToken);
    }

    private async Task ValidateLinesAsync(
        IReadOnlyList<RequestLineCreateRequest> lines,
        CancellationToken cancellationToken)
    {
        foreach (var line in lines)
        {
            if (line.Quantity <= 0)
            {
                throw Invalid("Each request quantity must be greater than zero.");
            }

            var validPair = await dbContext.ProductUnits.AnyAsync(
                item => item.ProductId == line.ProductId
                    && item.UnitId == line.UnitId,
                cancellationToken);
            var activeProduct = await dbContext.Products.AnyAsync(
                item => item.ProductId == line.ProductId && item.IsActive,
                cancellationToken);
            var activeUnit = await dbContext.Units.AnyAsync(
                item => item.UnitId == line.UnitId && item.IsActive,
                cancellationToken);
            if (!validPair || !activeProduct || !activeUnit)
            {
                throw Invalid($"Product {line.ProductId} is inactive or is not configured for unit {line.UnitId}.");
            }
        }

    }

    private async Task ValidateOriginalLinesAsync(
        IReadOnlyList<RequestLineCreateRequest> lines,
        long originalRequestId,
        CancellationToken cancellationToken)
    {
        var originalLineIds = lines
            .Select(line => line.OriginalRequestLineId!.Value)
            .ToArray();
        var originalLines = await dbContext.WmsRequestLines.AsNoTracking()
            .Where(line => originalLineIds.Contains(line.RequestLineId)
                && line.RequestId == originalRequestId)
            .ToDictionaryAsync(line => line.RequestLineId, cancellationToken);

        foreach (var line in lines)
        {
            var originalLineId = line.OriginalRequestLineId!.Value;
            if (!originalLines.TryGetValue(originalLineId, out var originalLine))
            {
                throw Invalid($"Original request line {originalLineId} does not belong to the selected original request.");
            }
            if (originalLine.ProductId != line.ProductId || originalLine.UnitId != line.UnitId)
            {
                throw Invalid("A child request line must preserve its original product and unit.");
            }
        }
    }

    private async Task<Warehouse> FindActiveWarehouseAsync(int warehouseId, CancellationToken cancellationToken)
    {
        var warehouse = await dbContext.Warehouses
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.WarehouseId == warehouseId && item.IsActive, cancellationToken);
        return warehouse ?? throw new RequestOperationException(
            StatusCodes.Status400BadRequest,
            "Invalid warehouse",
            $"Active warehouse {warehouseId} was not found.");
    }

    private async Task<WmsRequest> FindRequestAsync(long requestId, CancellationToken cancellationToken)
    {
        var request = await dbContext.WmsRequests
            .SingleOrDefaultAsync(item => item.RequestId == requestId, cancellationToken);
        return request ?? throw new RequestOperationException(
            StatusCodes.Status404NotFound,
            "Request not found",
            $"Request {requestId} was not found.");
    }

    private async Task<RequestDetailResponse> ToDetailAsync(
        WmsRequest request,
        CancellationToken cancellationToken)
    {
        var listItem = ToListItem(
            request,
            await dbContext.ApplicationUsers.AsNoTracking()
                .Where(item => item.Id == request.RequesterUserId)
                .Select(item => item.UserName ?? string.Empty)
                .SingleOrDefaultAsync(cancellationToken) ?? string.Empty,
            await LoadWarehouseCodesAsync(request, cancellationToken),
            await dbContext.WmsRequestLines.CountAsync(item => item.RequestId == request.RequestId, cancellationToken));

        var lines = await (
            from line in dbContext.WmsRequestLines.AsNoTracking()
            join product in dbContext.Products.AsNoTracking() on line.ProductId equals product.ProductId
            join unit in dbContext.Units.AsNoTracking() on line.UnitId equals unit.UnitId
            where line.RequestId == request.RequestId
            orderby line.RequestLineId
            select new RequestLineResponse(
                line.RequestLineId,
                product.ProductId,
                product.SKU,
                product.ProductName,
                unit.UnitId,
                unit.UnitCode,
                unit.UnitName,
                line.Quantity,
                line.Notes,
                line.OriginalRequestLineId))
            .ToListAsync(cancellationToken);
        var history = await (
            from entry in dbContext.WmsRequestHistory.AsNoTracking()
            join user in dbContext.ApplicationUsers.AsNoTracking()
                on entry.UserId equals user.Id into userGroup
            from user in userGroup.DefaultIfEmpty()
            where entry.RequestId == request.RequestId
            orderby entry.CreatedAt, entry.RequestHistoryId
            select new RequestHistoryResponse(
                entry.RequestHistoryId,
                user == null ? null : user.UserName,
                entry.ActionName,
                entry.FromStatus,
                entry.ToStatus,
                entry.Comment,
                entry.CreatedAt,
                entry.WarehouseId,
                entry.SourceAssignmentVersion))
            .ToListAsync(cancellationToken);
        return new RequestDetailResponse(listItem, lines, history);
    }

    private async Task<Dictionary<int, string>> LoadWarehouseCodesAsync(
        WmsRequest request,
        CancellationToken cancellationToken)
    {
        var ids = new[] { request.RequesterWarehouseId, request.SourceWarehouseId, request.DestinationWarehouseId }
            .Where(item => item.HasValue)
            .Select(item => item!.Value)
            .Distinct()
            .ToArray();
        return await dbContext.Warehouses.AsNoTracking()
            .Where(item => ids.Contains(item.WarehouseId))
            .ToDictionaryAsync(item => item.WarehouseId, item => item.WarehouseCode, cancellationToken);
    }

    private static RequestListItemResponse ToListItem(
        WmsRequest request,
        string requesterUserName,
        IReadOnlyDictionary<int, string> warehouseCodes,
        int lineCount) =>
        new(
            request.RequestId,
            request.RequestNumber,
            request.RequestType,
            request.Status,
            request.Reason,
            request.RequesterWarehouseId,
            request.RequesterWarehouseId.HasValue ? warehouseCodes.GetValueOrDefault(request.RequesterWarehouseId.Value) : null,
            request.SourceWarehouseId,
            request.SourceWarehouseId.HasValue ? warehouseCodes.GetValueOrDefault(request.SourceWarehouseId.Value) : null,
            request.DestinationWarehouseId,
            request.DestinationWarehouseId.HasValue ? warehouseCodes.GetValueOrDefault(request.DestinationWarehouseId.Value) : null,
            requesterUserName,
            lineCount,
            request.CreatedAt,
            request.UpdatedAt,
            request.OriginalRequestId);

    private async Task AddAdminNotificationsAsync(
        string title,
        string message,
        WmsRequest request,
        CancellationToken cancellationToken)
    {
        var adminUserIds = await (
            from userRole in dbContext.UserRoles
            join role in dbContext.Roles on userRole.RoleId equals role.Id
            join user in dbContext.ApplicationUsers on userRole.UserId equals user.Id
            where role.Name == SystemRoles.Admin && user.IsActive
            select user.Id)
            .Distinct()
            .ToListAsync(cancellationToken);
        foreach (var userId in adminUserIds)
        {
            AddNotification(userId, title, message, request);
        }
    }

    private async Task AddWarehouseNotificationAsync(
        int warehouseId,
        string title,
        string message,
        WmsRequest request,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var userIds = await (
            from assignment in dbContext.WarehouseEmployees
            join employee in dbContext.Employees on assignment.EmployeeId equals employee.EmployeeId
            join user in dbContext.ApplicationUsers on employee.EmployeeId equals user.EmployeeId
            where assignment.WarehouseId == warehouseId
                && assignment.AssignmentRole == WarehouseAssignmentRoles.Manager
                && assignment.AssignedTo == null
                && assignment.AssignedFrom <= today
                && employee.IsActive
                && user.IsActive
            select user.Id)
            .Distinct()
            .ToListAsync(cancellationToken);
        foreach (var userId in userIds)
        {
            AddNotification(userId, title, message, request);
        }
    }

    private void AddUserNotification(int userId, string title, string message, WmsRequest request)
    {
        AddNotification(userId, title, message, request);
    }

    private void AddNotification(int userId, string title, string message, WmsRequest request)
    {
        dbContext.WmsNotifications.Add(new WmsNotification
        {
            UserId = userId,
            RequestId = request.RequestId,
            Title = title,
            Message = message,
            Link = $"/requests/{request.RequestId}",
            CreatedAt = DateTime.UtcNow
        });
    }

    private void AddHistory(
        WmsRequest request,
        ClaimsPrincipal actor,
        string action,
        string? from,
        string? to,
        string? comment,
        int? warehouseId = null,
        int? sourceAssignmentVersion = null)
    {
        dbContext.WmsRequestHistory.Add(new WmsRequestHistory
        {
            Request = request,
            UserId = GetUserId(actor),
            ActionName = action,
            FromStatus = from,
            ToStatus = to,
            Comment = comment,
            WarehouseId = warehouseId,
            SourceAssignmentVersion = sourceAssignmentVersion,
            CreatedAt = DateTime.UtcNow
        });
    }

    private static void EnsureCanView(ClaimsPrincipal actor, WmsRequest request)
    {
        if (IsAdmin(actor))
        {
            return;
        }
        var userId = GetUserId(actor);
        var warehouseIds = GetWarehouseIds(actor);
        if (request.RequesterUserId == userId
            || (request.RequesterWarehouseId.HasValue && warehouseIds.Contains(request.RequesterWarehouseId.Value))
            || (request.SourceWarehouseId.HasValue && warehouseIds.Contains(request.SourceWarehouseId.Value))
            || (request.DestinationWarehouseId.HasValue && warehouseIds.Contains(request.DestinationWarehouseId.Value)))
        {
            return;
        }
        throw Forbidden("The request is outside the current user's scope.");
    }

    private static void EnsureOwnerOrAdmin(ClaimsPrincipal actor, WmsRequest request)
    {
        if (!IsAdmin(actor) && request.RequesterUserId != GetUserId(actor))
        {
            throw Forbidden("Only the request creator or an administrator can perform this action.");
        }
    }

    private static void EnsureAdmin(ClaimsPrincipal actor)
    {
        if (!IsAdmin(actor))
        {
            throw Forbidden("Administrator permission is required.");
        }
    }

    private static void EnsureStatus(WmsRequest request, string expectedStatus)
    {
        if (request.Status != expectedStatus)
        {
            throw new RequestOperationException(
                StatusCodes.Status409Conflict,
                "Request status conflict",
                $"Request status must be {expectedStatus}; current status is {request.Status}.");
        }
    }

    private static bool IsAdmin(ClaimsPrincipal actor) => actor.IsInRole(SystemRoles.Admin);

    private static int GetUserId(ClaimsPrincipal actor)
    {
        if (int.TryParse(actor.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId))
        {
            return userId;
        }
        throw new RequestOperationException(
            StatusCodes.Status401Unauthorized,
            "Authentication required",
            "The authenticated user identifier is missing.");
    }

    private static int? GetEmployeeId(ClaimsPrincipal actor) =>
        int.TryParse(actor.FindFirst("employee_id")?.Value, out var employeeId) ? employeeId : null;

    private static int[] GetWarehouseIds(ClaimsPrincipal actor) =>
        actor.FindAll("warehouse_scope")
            .Select(claim => int.TryParse(claim.Value.Split(':', 2)[0], out var id) ? id : 0)
            .Where(id => id > 0)
            .Distinct()
            .ToArray();

    private static bool HasWarehouseRole(
        ClaimsPrincipal actor,
        int warehouseId,
        params string[] roles)
    {
        if (IsAdmin(actor))
        {
            return true;
        }
        return actor.FindAll("warehouse_scope").Any(claim =>
        {
            var parts = claim.Value.Split(':', 2);
            return parts.Length == 2
                && int.TryParse(parts[0], out var id)
                && id == warehouseId
                && (roles.Length == 0 || roles.Contains(parts[1], StringComparer.Ordinal));
        });
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static RequestOperationException Invalid(string detail) =>
        new(StatusCodes.Status400BadRequest, "Invalid request", detail);

    private static RequestOperationException Conflict(string detail) =>
        new(StatusCodes.Status409Conflict, "Request conflict", detail);

    private static bool IsSqlError(DbUpdateException exception, params int[] numbers) =>
        exception.GetBaseException() is SqlException sqlException && numbers.Contains(sqlException.Number);

    private static RequestOperationException Forbidden(string detail) =>
        new(StatusCodes.Status403Forbidden, "Forbidden", detail);
}
