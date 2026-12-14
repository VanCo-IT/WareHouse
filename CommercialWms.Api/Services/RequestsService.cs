using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Claims;
using System.Text;
using CommercialWms.Api.Contracts.Requests;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Services;

public sealed class RequestsService(CommercialWmsDbContext dbContext) : IRequestsService
{
    private const int MaximumLines = 100;
    private const string ActiveReservation = "Active";
    private const string FulfilledReservation = "Fulfilled";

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
            var warehouseIds = GetWarehouseIds(actor);
            var centralManagerWarehouseIds = await GetActiveCentralManagerWarehouseIdsAsync(actor, cancellationToken);
            query = query.Where(item =>
                (item.RequesterWarehouseId.HasValue && warehouseIds.Contains(item.RequesterWarehouseId.Value))
                || (item.SourceWarehouseId.HasValue && warehouseIds.Contains(item.SourceWarehouseId.Value))
                || (item.DestinationWarehouseId.HasValue && warehouseIds.Contains(item.DestinationWarehouseId.Value))
                || dbContext.WmsRequestHistory.Any(history =>
                    history.RequestId == item.RequestId
                    && history.WarehouseId.HasValue
                    && warehouseIds.Contains(history.WarehouseId.Value))
                || (item.Status == WmsRequestStatuses.Pending
                    && (item.RequestType == WmsRequestTypes.Transfer || item.RequestType == WmsRequestTypes.Inbound)
                    && centralManagerWarehouseIds.Length > 0));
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
        await EnsureCanViewAsync(actor, request, cancellationToken);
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
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw Invalid("A request reason is required.");
        }

        var userId = GetUserId(actor);
        var admin = IsAdmin(actor);
        if (!admin && request.RequestType is not (
                WmsRequestTypes.Inbound or WmsRequestTypes.Outbound or WmsRequestTypes.Transfer))
        {
            throw Forbidden("Only an assigned branch manager or staff member may create a stock request.");
        }

        var requesterWarehouseId = request.RequesterWarehouseId;
        var sourceWarehouseId = request.SourceWarehouseId;
        var destinationWarehouseId = request.DestinationWarehouseId;
        if (!admin)
        {
            if (!requesterWarehouseId.HasValue
                || !HasWarehouseRole(
                    actor,
                    requesterWarehouseId.Value,
                    WarehouseAssignmentRoles.Manager,
                    WarehouseAssignmentRoles.Staff))
            {
                throw Forbidden("The requester must be assigned to the selected warehouse.");
            }

            var requesterWarehouse = await FindActiveWarehouseAsync(requesterWarehouseId.Value, cancellationToken);
            if (requesterWarehouse.WarehouseType != WarehouseTypes.Branch)
            {
                throw Invalid("Branch requests must originate from a branch warehouse.");
            }

            if (request.RequestType is WmsRequestTypes.Inbound or WmsRequestTypes.Transfer)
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
            && (!destinationWarehouseId.HasValue
                || (admin && !sourceWarehouseId.HasValue)
                || (sourceWarehouseId.HasValue && sourceWarehouseId == destinationWarehouseId)))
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
            await EnsureCanViewAsync(actor, originalRequest, cancellationToken);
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

    public async Task<RequestDetailResponse> UpdateDraftRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestDraftUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await FindRequestAsync(requestId, cancellationToken);
        EnsureOwnerOrAdmin(actor, entity);
        EnsureStatus(entity, WmsRequestStatuses.Draft);
        if (request.Lines is null || request.Lines.Count is 0 or > MaximumLines
            || string.IsNullOrWhiteSpace(request.Reason))
        {
            throw Invalid($"A draft requires a reason and between 1 and {MaximumLines} lines.");
        }

        await ValidateLinesAsync(request.Lines, cancellationToken);
        if (entity.OriginalRequestId.HasValue)
        {
            if (request.Lines.Any(line => !line.OriginalRequestLineId.HasValue)
                || request.Lines.Select(line => line.OriginalRequestLineId).Distinct().Count() != request.Lines.Count)
            {
                throw Invalid("Each child request line must reference a distinct original request line.");
            }
            await ValidateOriginalLinesAsync(request.Lines, entity.OriginalRequestId.Value, cancellationToken);
        }
        else if (request.Lines.Any(line => line.OriginalRequestLineId.HasValue))
        {
            throw Invalid("An original request line can only be set for a child request.");
        }

        var existingLines = await dbContext.WmsRequestLines
            .Where(item => item.RequestId == entity.RequestId)
            .ToListAsync(cancellationToken);
        dbContext.WmsRequestLines.RemoveRange(existingLines);
        foreach (var line in request.Lines)
        {
            dbContext.WmsRequestLines.Add(new WmsRequestLine
            {
                RequestId = entity.RequestId,
                OriginalRequestId = entity.OriginalRequestId,
                OriginalRequestIdKey = entity.OriginalRequestId ?? 0,
                OriginalRequestLineId = line.OriginalRequestLineId,
                LineageKind = entity.OriginalRequestId.HasValue
                    ? WmsRequestLineageKinds.Request
                    : WmsRequestLineageKinds.Root,
                ProductId = line.ProductId,
                UnitId = line.UnitId,
                Quantity = line.Quantity,
                Notes = Normalize(line.Notes)
            });
        }

        entity.Reason = request.Reason.Trim();
        entity.UpdatedAt = DateTime.UtcNow;
        AddHistory(entity, actor, "DraftUpdated", WmsRequestStatuses.Draft, WmsRequestStatuses.Draft,
            $"Draft updated; {request.Lines.Count} line(s).");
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
        if (IsWarehouseTransferRequest(entity))
        {
            await AddCentralManagerNotificationsAsync(
                "Yêu cầu cấp hàng mới",
                $"Yêu cầu {entity.RequestNumber} đang chờ kho tổng duyệt.",
                entity,
                cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return await ToDetailAsync(entity, cancellationToken);
    }

    public async Task<RequestDetailResponse> ApproveRequestAsync(
        ClaimsPrincipal actor,
        long requestId,
        RequestApprovalRequest request,
        CancellationToken cancellationToken)
    {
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
            if (entity.RequesterWarehouseId.HasValue
                && source.WarehouseType != WarehouseTypes.Central)
            {
                throw Invalid("A branch supply request must be sourced from a central warehouse.");
            }
            await EnsureCanApproveAsync(actor, entity, source, cancellationToken);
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
            if (entity.RequesterWarehouseId.HasValue
                && source.WarehouseType != WarehouseTypes.Central)
            {
                throw Invalid("A branch supply request must be sourced from a central warehouse.");
            }
            await EnsureCanApproveAsync(actor, entity, source, cancellationToken);
            entity.SourceWarehouseId = request.SourceWarehouseId;
        }
        else if (request.SourceWarehouseId.HasValue)
        {
            throw Invalid("A source warehouse can only be selected while approving an inbound or transfer request.");
        }
        else
        {
            EnsureAdmin(actor);
        }

        var requestLines = await dbContext.WmsRequestLines
            .Where(item => item.RequestId == entity.RequestId)
            .ToListAsync(cancellationToken);
        if (requestLines.Count == 0)
        {
            throw Invalid("A request without lines cannot be approved.");
        }
        if (request.Lines is not null)
        {
            if (request.Lines.Count != requestLines.Count
                || request.Lines.Select(item => item.RequestLineId).Distinct().Count() != requestLines.Count)
            {
                throw Invalid("Approval quantities must specify each request line exactly once.");
            }

            var approvalByLine = request.Lines.ToDictionary(item => item.RequestLineId);
            foreach (var line in requestLines)
            {
                if (!approvalByLine.TryGetValue(line.RequestLineId, out var approval)
                    || approval.ApprovedQuantity <= 0
                    || decimal.Round(approval.ApprovedQuantity, 3) != approval.ApprovedQuantity
                    || approval.ApprovedQuantity > line.Quantity)
                {
                    throw Invalid($"Approved quantity for request line {line.RequestLineId} must be positive and no greater than requested.");
                }
                line.ApprovedQuantity = approval.ApprovedQuantity;
            }
        }
        else
        {
            foreach (var line in requestLines)
            {
                line.ApprovedQuantity = line.Quantity;
            }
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
            IsWarehouseTransferRequest(entity) ? entity.SourceWarehouseId : null,
            IsWarehouseTransferRequest(entity) ? entity.SourceAssignmentVersion : null);
        if (IsWarehouseTransferRequest(entity) && entity.SourceWarehouseId.HasValue)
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
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw Invalid("A rejection reason is required.");
        }
        if (entity.Status is not (WmsRequestStatuses.Pending or WmsRequestStatuses.Approved))
        {
            throw Invalid("Only a pending or approved request can be rejected.");
        }
        int? reviewWarehouseId = null;
        if (entity.Status == WmsRequestStatuses.Pending
            && IsWarehouseTransferRequest(entity))
        {
            reviewWarehouseId = await EnsureCanReviewSupplyRequestAsync(actor, entity, cancellationToken);
        }
        else
        {
            EnsureAdmin(actor);
        }

        var previousStatus = entity.Status;
        entity.Status = WmsRequestStatuses.Rejected;
        entity.RejectedByUserId = GetUserId(actor);
        entity.RejectedAt = DateTime.UtcNow;
        entity.UpdatedAt = entity.RejectedAt.Value;
        AddHistory(
            entity,
            actor,
            "Rejected",
            previousStatus,
            entity.Status,
            request.Reason.Trim(),
            reviewWarehouseId);
        if (reviewWarehouseId.HasValue)
        {
            await AddAdminNotificationsAsync(
                "Yêu cầu bị từ chối",
                $"Yêu cầu {entity.RequestNumber} bị từ chối: {request.Reason.Trim()}",
                entity,
                cancellationToken);
        }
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
        if (!IsWarehouseTransferRequest(entity) || !entity.SourceWarehouseId.HasValue)
        {
            throw Invalid("Only an approved warehouse transfer can receive a source warehouse response.");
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
        AddUserNotification(
            entity.RequesterUserId,
            accept ? "Kho nguồn đã chấp nhận" : "Kho nguồn từ chối",
            accept
                ? $"Kho nguồn đã chấp nhận yêu cầu {entity.RequestNumber}."
                : $"Kho nguồn từ chối yêu cầu {entity.RequestNumber}: {comment}",
            entity);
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
        if (!IsWarehouseTransferRequest(entity) || entity.Status != WmsRequestStatuses.Approved)
        {
            throw Invalid("Only an approved warehouse transfer request can be reassigned to another source warehouse.");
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
        if (entity.RequesterWarehouseId.HasValue && source.WarehouseType != WarehouseTypes.Central)
        {
            throw Invalid("A branch supply request must be assigned to a central source warehouse.");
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
        if (!IsWarehouseTransferRequest(entity)
            || entity.Status != WmsRequestStatuses.Approved
            || !entity.SourceWarehouseId.HasValue
            || !entity.DestinationWarehouseId.HasValue
            || !entity.ApprovedByUserId.HasValue
            || !entity.ApprovedAt.HasValue)
        {
            throw Invalid("Only an approved warehouse request with assigned source and destination warehouses can create a stock transfer.");
        }
        EnsureAdminOrWarehouseManager(actor, entity.SourceWarehouseId.Value);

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
        if (request.Details.Any(item =>
                item.Quantity <= 0 || decimal.Round(item.Quantity, 3) != item.Quantity))
        {
            throw Invalid("Each stock transfer detail quantity must be positive and support no more than three decimal places.");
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
                || total != (item.Value.ApprovedQuantity ?? item.Value.Quantity)))
        {
            throw Invalid("The total transfer detail quantity for each request line must equal its approved quantity.");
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
                ReceivedQuantity = 0,
                ShippedQuantity = 0,
                QcAcceptedQuantity = 0,
                QcRejectedQuantity = 0
            });
        }

        var allocationsByBalance = details
            .GroupBy(item => (item.LotId, item.SourceBinId))
            .ToDictionary(group => group.Key, group => group.Sum(item => item.RequestedQuantity));
        var allocationLotIds = allocationsByBalance.Keys.Select(item => item.LotId).Distinct().ToArray();
        var allocationBinIds = allocationsByBalance.Keys.Select(item => item.SourceBinId).Distinct().ToArray();
        var allocationBalances = await dbContext.InventoryBalances
            .Where(item => allocationLotIds.Contains(item.LotId) && allocationBinIds.Contains(item.BinId))
            .ToListAsync(cancellationToken);
        var allocationBalanceByKey = allocationBalances.ToDictionary(item => (item.LotId, item.BinId));
        foreach (var (key, quantity) in allocationsByBalance)
        {
            if (!allocationBalanceByKey.TryGetValue(key, out var balance)
                || balance.QuantityOnHand - balance.QuantityReserved < quantity)
            {
                throw Conflict($"The allocation exceeds available stock for lot {key.LotId} in source bin {key.SourceBinId}.");
            }
        }
        foreach (var (key, quantity) in allocationsByBalance)
        {
            var balance = allocationBalanceByKey[key];
            balance.QuantityReserved += quantity;
            balance.UpdatedAt = DateTime.UtcNow;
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
            Status = "Approved",
            Note = $"Created from request {entity.RequestNumber}"
        };
        dbContext.StockTransfers.Add(transfer);
        var previousStatus = entity.Status;
        entity.Status = WmsRequestStatuses.InProgress;
        entity.UpdatedAt = DateTime.UtcNow;
        AddHistory(
            entity,
            actor,
            "StockTransferCreated",
            previousStatus,
            entity.Status,
            $"Transfer {transfer.TransferNumber} created with {details.Count} detail(s).",
            warehouseId: entity.SourceWarehouseId);
        AddUserNotification(
            entity.RequesterUserId,
            "Đã điều phối cấp hàng",
            $"Yêu cầu {entity.RequestNumber} đã được lập phiếu điều chuyển và giữ lượng đã phân bổ; hàng chưa xuất kho.",
            entity);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            foreach (var detail in details)
            {
                detail.TransferId = transfer.TransferId;
            }
            dbContext.StockTransferDetails.AddRange(details);
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.StockReservations.AddRange(details.Select(detail => new StockReservation
            {
                LotId = detail.LotId,
                BinId = detail.SourceBinId,
                StockTransferDetailId = detail.TransferDetailId,
                ReservedQuantity = detail.RequestedQuantity,
                Status = ActiveReservation,
                CreatedAt = DateTime.UtcNow
            }));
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

    public async Task<RequestStockTransferAllocationOptionsResponse> GetStockTransferAllocationOptionsAsync(
        ClaimsPrincipal actor,
        long requestId,
        CancellationToken cancellationToken)
    {
        var entity = await FindRequestAsync(requestId, cancellationToken);
        if (!IsWarehouseTransferRequest(entity)
            || entity.Status != WmsRequestStatuses.Approved
            || !entity.SourceWarehouseId.HasValue
            || !entity.DestinationWarehouseId.HasValue
            || await dbContext.StockTransfers.AnyAsync(
                item => item.WmsRequestId == entity.RequestId,
                cancellationToken))
        {
            throw Invalid("Allocation options are available only for an approved warehouse request without an existing transfer.");
        }

        EnsureAdminOrWarehouseManager(actor, entity.SourceWarehouseId.Value);

        var source = await FindActiveWarehouseAsync(entity.SourceWarehouseId.Value, cancellationToken);
        var destination = await FindActiveWarehouseAsync(entity.DestinationWarehouseId.Value, cancellationToken);
        if (source.WarehouseType is not (WarehouseTypes.Central or WarehouseTypes.Branch)
            || destination.WarehouseType is not (WarehouseTypes.Central or WarehouseTypes.Branch))
        {
            throw Invalid("The source and destination warehouses must be classified central or branch warehouses.");
        }

        var accepted = await dbContext.WmsRequestHistory.AnyAsync(
            item => item.RequestId == entity.RequestId
                && item.ActionName == "SourceAccepted"
                && item.WarehouseId == entity.SourceWarehouseId
                && item.SourceAssignmentVersion == entity.SourceAssignmentVersion,
            cancellationToken);
        if (!accepted)
        {
            throw Invalid("The currently assigned source warehouse must accept the request before allocation.");
        }

        var destinationBins = await (
            from bin in dbContext.WarehouseBins.AsNoTracking()
            join shelf in dbContext.WarehouseShelves.AsNoTracking() on bin.ShelfId equals shelf.ShelfId
            join rack in dbContext.WarehouseRacks.AsNoTracking() on shelf.RackId equals rack.RackId
            join aisle in dbContext.WarehouseAisles.AsNoTracking() on rack.AisleId equals aisle.AisleId
            join zone in dbContext.WarehouseZones.AsNoTracking() on aisle.ZoneId equals zone.ZoneId
            where zone.WarehouseId == destination.WarehouseId && bin.IsActive
            orderby bin.BinCode
            select new RequestDestinationBinResponse(bin.BinId, bin.BinCode))
            .ToListAsync(cancellationToken);

        return new RequestStockTransferAllocationOptionsResponse(
            source.WarehouseId,
            destination.WarehouseId,
            destinationBins);
    }

    public async Task<RequestDetailResponse> ShipStockTransferAsync(
        ClaimsPrincipal actor,
        long requestId,
        StockTransferShipmentRequest operation,
        CancellationToken cancellationToken)
    {
        ValidateOperation(operation.OperationId, operation.Details.Select(item => (item.TransferDetailId, item.Quantity)));
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var request = await FindRequestAsync(requestId, cancellationToken);
        EnsureWarehouseTransferRoute(request);
        var transfer = await FindStockTransferAsync(requestId, cancellationToken);
        EnsureWarehouseRole(
            actor,
            transfer.SourceWarehouseId,
            WarehouseAssignmentRoles.Manager,
            WarehouseAssignmentRoles.Staff);
        var payloadHash = HashOperation(
            "ShipmentConfirmed",
            operation.Details.Select(item => $"{item.TransferDetailId}:{FormatQuantity(item.Quantity)}"),
            operation.Comment);
        if (await IsOperationReplayAsync(actor, requestId, operation.OperationId, "ShipmentConfirmed", payloadHash, cancellationToken))
        {
            return await ToDetailAsync(request, cancellationToken);
        }
        EnsureWarehouseTransfer(request);

        var details = await LoadTransferDetailsAsync(transfer.TransferId, operation.Details.Select(item => item.TransferDetailId), cancellationToken);
        var quantityByDetail = operation.Details.ToDictionary(item => item.TransferDetailId, item => item.Quantity);
        var binWarehouseIds = await LoadBinWarehouseIdsAsync(
            details.Select(item => item.SourceBinId).Distinct().ToArray(),
            cancellationToken);
        if (details.Any(item => !binWarehouseIds.TryGetValue(item.SourceBinId, out var warehouseId)
                || warehouseId != transfer.SourceWarehouseId))
        {
            throw Conflict("A transfer source bin is inactive or no longer belongs to the assigned source warehouse.");
        }

        var balanceKeys = details
            .Select(item => (item.LotId, item.SourceBinId))
            .Distinct()
            .ToArray();
        var lotIds = balanceKeys.Select(item => item.LotId).Distinct().ToArray();
        var sourceBinIds = balanceKeys.Select(item => item.SourceBinId).Distinct().ToArray();
        var balances = await dbContext.InventoryBalances
            .Where(item => lotIds.Contains(item.LotId) && sourceBinIds.Contains(item.BinId))
            .ToListAsync(cancellationToken);
        var balanceByKey = balances.ToDictionary(item => (item.LotId, item.BinId));
        var transferDetailIds = details.Select(item => item.TransferDetailId).ToArray();
        var reservations = await dbContext.StockReservations
            .Where(item => item.StockTransferDetailId.HasValue
                && transferDetailIds.Contains(item.StockTransferDetailId.Value))
            .ToDictionaryAsync(item => item.StockTransferDetailId!.Value, cancellationToken);
        foreach (var detail in details)
        {
            if (!detail.ShippedQuantity.HasValue)
            {
                throw Conflict("Legacy transfer shipment quantity is unknown and must be reconciled before shipping.");
            }
            if (!reservations.TryGetValue(detail.TransferDetailId, out var reservation)
                || reservation.Status != ActiveReservation
                || reservation.LotId != detail.LotId
                || reservation.BinId != detail.SourceBinId
                || reservation.ReservedQuantity != detail.RequestedQuantity - detail.ShippedQuantity.Value
                || reservation.ReservedQuantity < quantityByDetail[detail.TransferDetailId])
            {
                throw Conflict($"The stock reservation for transfer detail {detail.TransferDetailId} is missing or inconsistent.");
            }
            if (detail.ShippedQuantity.Value + quantityByDetail[detail.TransferDetailId] > detail.RequestedQuantity)
            {
                throw Conflict($"Shipment exceeds the approved quantity for transfer detail {detail.TransferDetailId}.");
            }
        }

        var requestedByBalance = details
            .GroupBy(item => (item.LotId, item.SourceBinId))
            .ToDictionary(group => group.Key, group => group.Sum(item => quantityByDetail[item.TransferDetailId]));
        foreach (var (key, quantity) in requestedByBalance)
        {
            if (!balanceByKey.TryGetValue(key, out var balance)
                || balance.QuantityOnHand < quantity
                || balance.QuantityReserved < quantity)
            {
                throw Conflict($"Reserved stock is insufficient for lot {key.LotId} in source bin {key.SourceBinId}.");
            }
        }

        var now = DateTime.UtcNow;
        foreach (var detail in details)
        {
            var quantity = quantityByDetail[detail.TransferDetailId];
            var reservation = reservations[detail.TransferDetailId];
            reservation.ReservedQuantity -= quantity;
            if (reservation.ReservedQuantity == 0)
            {
                reservation.Status = FulfilledReservation;
            }
            detail.ShippedQuantity += quantity;
            dbContext.InventoryTransactions.Add(new InventoryTransaction
            {
                LotId = detail.LotId,
                WarehouseId = transfer.SourceWarehouseId,
                BinId = detail.SourceBinId,
                TransactionType = "TransferOut",
                QuantityChange = -quantity,
                ReferenceType = "StockTransferShipment",
                ReferenceId = detail.TransferDetailId,
                OccurredAt = now,
                CreatedByEmployeeId = GetEmployeeId(actor),
                Note = Normalize(operation.Comment)
            });
        }
        foreach (var (key, quantity) in requestedByBalance)
        {
            var balance = balanceByKey[key];
            balance.QuantityOnHand -= quantity;
            balance.QuantityReserved -= quantity;
            balance.UpdatedAt = now;
        }

        await UpdateTransferProgressAsync(
            request,
            transfer,
            actor,
            transfer.SourceWarehouseId,
            cancellationToken);
        AddOperationHistory(
            request,
            actor,
            "ShipmentConfirmed",
            operation.Comment,
            operation.OperationId,
            payloadHash,
            transfer.SourceWarehouseId);
        AddUserNotification(
            request.RequesterUserId,
            "Yêu cầu đã xuất kho",
            $"Kho nguồn đã xác nhận xuất một đợt cho yêu cầu {request.RequestNumber}.",
            request);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsSqlError(exception, 2601, 2627, 1205))
        {
            throw Conflict("The shipment operation was already recorded or conflicted concurrently; retry using the same operation ID.");
        }
        catch (SqlException exception) when (exception.Number == 1205)
        {
            throw Conflict("The shipment operation conflicted with another transaction; retry using the same operation ID.");
        }
        return await ToDetailAsync(request, cancellationToken);
    }

    public async Task<RequestDetailResponse> ReceiveStockTransferAsync(
        ClaimsPrincipal actor,
        long requestId,
        StockTransferReceiptRequest operation,
        CancellationToken cancellationToken)
    {
        ValidateOperation(operation.OperationId, operation.Details.Select(item => (item.TransferDetailId, item.Quantity)));
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var request = await FindRequestAsync(requestId, cancellationToken);
        EnsureWarehouseTransferRoute(request);
        var transfer = await FindStockTransferAsync(requestId, cancellationToken);
        EnsureWarehouseRole(
            actor,
            transfer.DestinationWarehouseId,
            WarehouseAssignmentRoles.Manager,
            WarehouseAssignmentRoles.Staff);
        var payloadHash = HashOperation(
            "ReceiptConfirmed",
            operation.Details.Select(item => $"{item.TransferDetailId}:{FormatQuantity(item.Quantity)}"),
            operation.Comment);
        if (await IsOperationReplayAsync(actor, requestId, operation.OperationId, "ReceiptConfirmed", payloadHash, cancellationToken))
        {
            return await ToDetailAsync(request, cancellationToken);
        }
        EnsureWarehouseTransfer(request);

        var details = await LoadTransferDetailsAsync(transfer.TransferId, operation.Details.Select(item => item.TransferDetailId), cancellationToken);
        var quantityByDetail = operation.Details.ToDictionary(item => item.TransferDetailId, item => item.Quantity);
        foreach (var detail in details)
        {
            if (!detail.ShippedQuantity.HasValue
                || detail.ReceivedQuantity + quantityByDetail[detail.TransferDetailId] > detail.ShippedQuantity.Value)
            {
                throw Conflict($"Received quantity exceeds shipped quantity for transfer detail {detail.TransferDetailId}.");
            }
            detail.ReceivedQuantity += quantityByDetail[detail.TransferDetailId];
        }

        await UpdateTransferProgressAsync(
            request,
            transfer,
            actor,
            transfer.DestinationWarehouseId,
            cancellationToken);
        AddOperationHistory(
            request,
            actor,
            "ReceiptConfirmed",
            operation.Comment,
            operation.OperationId,
            payloadHash,
            transfer.DestinationWarehouseId);
        AddUserNotification(
            request.RequesterUserId,
            "Đã xác nhận nhận hàng",
            $"Kho đích đã xác nhận nhận một đợt cho yêu cầu {request.RequestNumber}; tồn khả dụng chưa tăng cho đến khi QC đạt.",
            request);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsSqlError(exception, 2601, 2627, 1205))
        {
            throw Conflict("The receipt operation was already recorded or conflicted concurrently; retry using the same operation ID.");
        }
        catch (SqlException exception) when (exception.Number == 1205)
        {
            throw Conflict("The receipt operation conflicted with another transaction; retry using the same operation ID.");
        }
        return await ToDetailAsync(request, cancellationToken);
    }

    public async Task<RequestDetailResponse> RecordStockTransferQualityAsync(
        ClaimsPrincipal actor,
        long requestId,
        StockTransferQualityRequest operation,
        CancellationToken cancellationToken)
    {
        if (operation.OperationId == Guid.Empty
            || operation.Details.Count == 0
            || operation.Details.Select(item => item.TransferDetailId).Distinct().Count() != operation.Details.Count
            || operation.Details.Any(item =>
                item.QcAcceptedQuantity < 0
                || item.QcRejectedQuantity < 0
                || decimal.Round(item.QcAcceptedQuantity, 3) != item.QcAcceptedQuantity
                || decimal.Round(item.QcRejectedQuantity, 3) != item.QcRejectedQuantity
                || item.QcAcceptedQuantity + item.QcRejectedQuantity <= 0))
        {
            throw Invalid("A quality operation requires a unique operation ID and positive, three-decimal quantities.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var request = await FindRequestAsync(requestId, cancellationToken);
        EnsureWarehouseTransferRoute(request);
        var transfer = await FindStockTransferAsync(requestId, cancellationToken);
        EnsureWarehouseRole(
            actor,
            transfer.DestinationWarehouseId,
            WarehouseAssignmentRoles.Manager,
            WarehouseAssignmentRoles.QualityControl);
        var payloadHash = HashOperation(
            "QualityRecorded",
            operation.Details.Select(item =>
                $"{item.TransferDetailId}:{FormatQuantity(item.QcAcceptedQuantity)}:{FormatQuantity(item.QcRejectedQuantity)}"),
            operation.Comment);
        if (await IsOperationReplayAsync(actor, requestId, operation.OperationId, "QualityRecorded", payloadHash, cancellationToken))
        {
            return await ToDetailAsync(request, cancellationToken);
        }
        EnsureWarehouseTransfer(request);

        var details = await LoadTransferDetailsAsync(transfer.TransferId, operation.Details.Select(item => item.TransferDetailId), cancellationToken);
        var qualityByDetail = operation.Details.ToDictionary(item => item.TransferDetailId);
        foreach (var detail in details)
        {
            var quality = qualityByDetail[detail.TransferDetailId];
            if (!detail.QcAcceptedQuantity.HasValue
                || !detail.QcRejectedQuantity.HasValue
                || detail.QcAcceptedQuantity.Value + detail.QcRejectedQuantity.Value
                    + quality.QcAcceptedQuantity + quality.QcRejectedQuantity
                > detail.ReceivedQuantity)
            {
                throw Conflict($"Quality-classified quantity exceeds received quantity for transfer detail {detail.TransferDetailId}.");
            }
        }

        var destinationBins = await LoadBinWarehouseIdsAsync(
            details.Select(item => item.DestinationBinId).Distinct().ToArray(),
            cancellationToken);
        if (details.Any(item => !destinationBins.TryGetValue(item.DestinationBinId, out var warehouseId)
                || warehouseId != transfer.DestinationWarehouseId))
        {
            throw Conflict("A transfer destination bin is inactive or no longer belongs to the destination warehouse.");
        }

        var acceptedByBalance = details
            .Select(item => new
            {
                Detail = item,
                Accepted = qualityByDetail[item.TransferDetailId].QcAcceptedQuantity
            })
            .Where(item => item.Accepted > 0)
            .GroupBy(item => (item.Detail.LotId, item.Detail.DestinationBinId))
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Accepted));
        var balanceKeys = acceptedByBalance.Keys.ToArray();
        var acceptedLotIds = balanceKeys.Select(item => item.LotId).Distinct().ToArray();
        var destinationBinIds = balanceKeys.Select(item => item.DestinationBinId).Distinct().ToArray();
        var balances = await dbContext.InventoryBalances
            .Where(item => acceptedLotIds.Contains(item.LotId) && destinationBinIds.Contains(item.BinId))
            .ToListAsync(cancellationToken);
        var balanceByKey = balances.ToDictionary(item => (item.LotId, item.BinId));
        foreach (var (key, quantity) in acceptedByBalance)
        {
            if (!balanceByKey.TryGetValue(key, out var balance))
            {
                balance = new InventoryBalance
                {
                    LotId = key.LotId,
                    BinId = key.DestinationBinId,
                    QuantityOnHand = 0,
                    QuantityReserved = 0,
                    UpdatedAt = DateTime.UtcNow
                };
                balanceByKey.Add(key, balance);
                dbContext.InventoryBalances.Add(balance);
            }
            if (balance.QuantityOnHand + quantity > 999_999_999_999_999.999m)
            {
                throw Conflict("Accepted quantity would exceed the destination bin balance limit.");
            }
        }

        var now = DateTime.UtcNow;
        foreach (var detail in details)
        {
            var quality = qualityByDetail[detail.TransferDetailId];
            detail.QcAcceptedQuantity = detail.QcAcceptedQuantity!.Value + quality.QcAcceptedQuantity;
            detail.QcRejectedQuantity = detail.QcRejectedQuantity!.Value + quality.QcRejectedQuantity;
            if (quality.QcAcceptedQuantity > 0)
            {
                dbContext.InventoryTransactions.Add(new InventoryTransaction
                {
                    LotId = detail.LotId,
                    WarehouseId = transfer.DestinationWarehouseId,
                    BinId = detail.DestinationBinId,
                    TransactionType = "TransferIn",
                    QuantityChange = quality.QcAcceptedQuantity,
                    ReferenceType = "StockTransferQuality",
                    ReferenceId = detail.TransferDetailId,
                    OccurredAt = now,
                    CreatedByEmployeeId = GetEmployeeId(actor),
                    Note = Normalize(operation.Comment)
                });
            }
        }
        foreach (var (key, quantity) in acceptedByBalance)
        {
            var balance = balanceByKey[key];
            balance.QuantityOnHand += quantity;
            balance.UpdatedAt = now;
        }

        await UpdateTransferProgressAsync(
            request,
            transfer,
            actor,
            transfer.DestinationWarehouseId,
            cancellationToken);
        AddOperationHistory(
            request,
            actor,
            "QualityRecorded",
            operation.Comment,
            operation.OperationId,
            payloadHash,
            transfer.DestinationWarehouseId);
        AddUserNotification(
            request.RequesterUserId,
            "Đã hoàn tất kiểm tra chất lượng",
            $"Kho đích đã ghi nhận QC cho yêu cầu {request.RequestNumber}; chỉ lượng đạt được cộng vào tồn khả dụng.",
            request);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsSqlError(exception, 2601, 2627, 1205))
        {
            throw Conflict("The quality operation was already recorded or conflicted concurrently; retry using the same operation ID.");
        }
        catch (SqlException exception) when (exception.Number == 1205)
        {
            throw Conflict("The quality operation conflicted with another transaction; retry using the same operation ID.");
        }
        return await ToDetailAsync(request, cancellationToken);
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
        if (IsWarehouseTransferRequest(entity))
        {
            throw Invalid("Create a StockTransfer after source acceptance instead of starting a supply request directly.");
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
        if (await dbContext.StockTransfers.AnyAsync(item => item.WmsRequestId == entity.RequestId, cancellationToken))
        {
            throw Conflict("A request cannot be cancelled after its stock transfer has been created.");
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
            if (line.Quantity <= 0 || decimal.Round(line.Quantity, 3) != line.Quantity)
            {
                throw Invalid("Each request quantity must be positive and support no more than three decimal places.");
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

    private async Task EnsureCanApproveAsync(
        ClaimsPrincipal actor,
        WmsRequest request,
        Warehouse source,
        CancellationToken cancellationToken)
    {
        if (IsAdmin(actor))
        {
            return;
        }
        if (GetUserId(actor) == request.RequesterUserId
            || source.WarehouseType != WarehouseTypes.Central
            || !HasWarehouseRole(actor, source.WarehouseId, WarehouseAssignmentRoles.Manager))
        {
            throw Forbidden("Approval requires an authorized central-warehouse manager who is not the requester.");
        }
        await Task.CompletedTask;
    }

        private async Task<StockTransfer> FindStockTransferAsync(long requestId, CancellationToken cancellationToken)
        {
            var assignment = await dbContext.WmsRequests.AsNoTracking()
                .Where(item => item.RequestId == requestId)
                .Select(item => new
                {
                    item.SourceWarehouseId,
                    item.DestinationWarehouseId,
                    item.SourceAssignmentVersion,
                    item.ApprovedByUserId,
                    item.ApprovedAt
                })
                .SingleOrDefaultAsync(cancellationToken);
            if (assignment?.SourceWarehouseId is not int sourceWarehouseId
                || assignment.DestinationWarehouseId is not int destinationWarehouseId
                || !assignment.ApprovedByUserId.HasValue
                || !assignment.ApprovedAt.HasValue
                || !await dbContext.WmsRequestHistory.AnyAsync(
                    item => item.RequestId == requestId
                        && item.ActionName == "SourceAccepted"
                        && item.WarehouseId == sourceWarehouseId
                        && item.SourceAssignmentVersion == assignment.SourceAssignmentVersion,
                    cancellationToken))
            {
                throw Invalid("The current source assignment must be approved and accepted before transfer operations.");
            }

            var transfer = await dbContext.StockTransfers.SingleOrDefaultAsync(
                    item => item.WmsRequestId == requestId,
                    cancellationToken);
            if (transfer is not null
                && (transfer.SourceWarehouseId != sourceWarehouseId
                    || transfer.DestinationWarehouseId != destinationWarehouseId))
            {
                throw Conflict("The stock transfer warehouse route does not match the currently approved request.");
            }
            if (transfer is not null
                && await dbContext.StockTransferDetails.AnyAsync(
                    item => item.TransferId == transfer.TransferId
                        && (!item.ShippedQuantity.HasValue
                            || !item.QcAcceptedQuantity.HasValue
                            || !item.QcRejectedQuantity.HasValue),
                    cancellationToken))
            {
                throw Conflict("Legacy transfer quantities are unknown and must be reconciled before fulfillment can continue.");
            }
            return transfer
                ?? throw new RequestOperationException(
                    StatusCodes.Status409Conflict,
                    "Stock transfer not created",
                    "Create the approved stock transfer before recording shipment or receipt operations.");
        }

        private async Task<List<StockTransferDetail>> LoadTransferDetailsAsync(
            long transferId,
            IEnumerable<long> transferDetailIds,
            CancellationToken cancellationToken)
        {
            var ids = transferDetailIds.Distinct().ToArray();
            var details = await dbContext.StockTransferDetails
                .Where(item => item.TransferId == transferId && ids.Contains(item.TransferDetailId))
                .ToListAsync(cancellationToken);
            if (details.Count != ids.Length)
            {
                throw Invalid("One or more transfer details do not belong to this request's stock transfer.");
            }
            return details;
        }

        private async Task<Dictionary<int, int>> LoadBinWarehouseIdsAsync(
            int[] binIds,
            CancellationToken cancellationToken)
        {
            return await (
                from bin in dbContext.WarehouseBins.AsNoTracking()
                join shelf in dbContext.WarehouseShelves.AsNoTracking() on bin.ShelfId equals shelf.ShelfId
                join rack in dbContext.WarehouseRacks.AsNoTracking() on shelf.RackId equals rack.RackId
                join aisle in dbContext.WarehouseAisles.AsNoTracking() on rack.AisleId equals aisle.AisleId
                join zone in dbContext.WarehouseZones.AsNoTracking() on aisle.ZoneId equals zone.ZoneId
                join warehouse in dbContext.Warehouses.AsNoTracking() on zone.WarehouseId equals warehouse.WarehouseId
                where binIds.Contains(bin.BinId) && bin.IsActive && warehouse.IsActive
                select new { bin.BinId, warehouse.WarehouseId })
                .ToDictionaryAsync(item => item.BinId, item => item.WarehouseId, cancellationToken);
        }

        private async Task<bool> IsOperationReplayAsync(
            ClaimsPrincipal actor,
            long requestId,
            Guid operationId,
            string action,
            string payloadHash,
            CancellationToken cancellationToken)
        {
            var existing = await dbContext.WmsRequestHistory.AsNoTracking()
                .SingleOrDefaultAsync(
                    item => item.RequestId == requestId && item.OperationId == operationId,
                    cancellationToken);
            if (existing is null)
            {
                return false;
            }
            if (existing.ActionName != action
                || existing.OperationPayloadHash != payloadHash
                || existing.UserId != GetUserId(actor))
            {
                throw Conflict("The operation ID was already used with a different actor, action, or payload.");
            }
            return true;
        }

        private async Task UpdateTransferProgressAsync(
            WmsRequest request,
            StockTransfer transfer,
            ClaimsPrincipal actor,
            int warehouseId,
            CancellationToken cancellationToken)
        {
            var transferDetails = await dbContext.StockTransferDetails
                .Where(item => item.TransferId == transfer.TransferId)
                .ToListAsync(cancellationToken);
            var approvedQuantities = await dbContext.WmsRequestLines.AsNoTracking()
                .Where(item => item.RequestId == request.RequestId)
                .Select(item => item.ApprovedQuantity ?? item.Quantity)
                .ToListAsync(cancellationToken);
            var approvedTarget = approvedQuantities.Sum();
            if (transferDetails.Any(item =>
                    !item.ShippedQuantity.HasValue
                    || !item.QcAcceptedQuantity.HasValue
                    || !item.QcRejectedQuantity.HasValue))
            {
                throw Conflict("Legacy transfer quantities are unknown and must be reconciled before fulfillment can continue.");
            }
            var shipped = transferDetails.Sum(item => item.ShippedQuantity!.Value);
            var received = transferDetails.Sum(item => item.ReceivedQuantity);
            var classified = transferDetails.Sum(item => item.QcAcceptedQuantity!.Value + item.QcRejectedQuantity!.Value);
            var completed = approvedTarget > 0
                && shipped == approvedTarget
                && received == shipped
                && classified == received;
            var newRequestStatus = completed
                ? WmsRequestStatuses.Completed
                : received > 0
                    ? WmsRequestStatuses.PartiallyReceived
                    : shipped == approvedTarget
                        ? WmsRequestStatuses.Shipped
                        : shipped > 0
                            ? WmsRequestStatuses.PartiallyFulfilled
                            : WmsRequestStatuses.InProgress;
            var newTransferStatus = completed
                ? "Completed"
                : received > 0
                    ? "PartiallyReceived"
                    : shipped > 0
                        ? "InTransit"
                        : "Approved";

            var previousStatus = request.Status;
            request.Status = newRequestStatus;
            request.UpdatedAt = DateTime.UtcNow;
            transfer.Status = newTransferStatus;
            if (completed)
            {
                request.CompletedAt ??= request.UpdatedAt;
            }
            if (previousStatus != newRequestStatus)
            {
                AddHistory(
                    request,
                    actor,
                    "FulfillmentStatusChanged",
                    previousStatus,
                    newRequestStatus,
                    $"Transfer {transfer.TransferNumber}: shipped {shipped}/{approvedTarget}, received {received}, QC classified {classified}.",
                    warehouseId: warehouseId);
            }
        }

        private static void ValidateOperation(Guid operationId, IEnumerable<(long TransferDetailId, decimal Quantity)> details)
        {
            var items = details.ToArray();
            if (operationId == Guid.Empty
                || items.Length is 0 or > MaximumLines
                || items.Select(item => item.TransferDetailId).Distinct().Count() != items.Length
                || items.Any(item =>
                    item.TransferDetailId <= 0
                    || item.Quantity <= 0
                    || decimal.Round(item.Quantity, 3) != item.Quantity))
            {
                throw Invalid("An operation requires a unique operation ID and positive quantities with at most three decimal places.");
            }
        }

        private static string HashOperation(string action, IEnumerable<string> values, string? comment)
        {
            var content = $"{action}|{string.Join("|", values.OrderBy(value => value, StringComparer.Ordinal))}|{Normalize(comment)}";
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        }

        private static string FormatQuantity(decimal quantity) =>
            quantity.ToString("0.000", CultureInfo.InvariantCulture);

        private void AddOperationHistory(
            WmsRequest request,
            ClaimsPrincipal actor,
            string action,
            string? comment,
            Guid operationId,
            string payloadHash,
            int warehouseId)
        {
            AddHistory(
                request,
                actor,
                action,
                request.Status,
                request.Status,
                Normalize(comment),
                warehouseId: warehouseId,
                operationId: operationId,
                operationPayloadHash: payloadHash);
        }

        private static bool IsWarehouseTransferRequest(WmsRequest request) =>
            request.RequestType is WmsRequestTypes.Transfer or WmsRequestTypes.Inbound;

        private static void EnsureWarehouseTransfer(WmsRequest request)
        {
            EnsureWarehouseTransferRoute(request);
            if (request.Status is WmsRequestStatuses.Completed or WmsRequestStatuses.Cancelled or WmsRequestStatuses.Rejected)
            {
                throw Conflict("A completed, cancelled, or rejected request cannot be fulfilled.");
            }
        }

        private static void EnsureWarehouseTransferRoute(WmsRequest request)
        {
            if (!IsWarehouseTransferRequest(request)
                || !request.SourceWarehouseId.HasValue
                || !request.DestinationWarehouseId.HasValue)
            {
                throw Invalid("The request is not an approved warehouse-to-warehouse supply request.");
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

        var lineRows = await (
            from line in dbContext.WmsRequestLines.AsNoTracking()
            join product in dbContext.Products.AsNoTracking() on line.ProductId equals product.ProductId
            join unit in dbContext.Units.AsNoTracking() on line.UnitId equals unit.UnitId
            where line.RequestId == request.RequestId
            orderby line.RequestLineId
            select new
            {
                line.RequestLineId,
                product.ProductId,
                product.SKU,
                product.ProductName,
                unit.UnitId,
                unit.UnitCode,
                unit.UnitName,
                line.Quantity,
                line.ApprovedQuantity,
                line.Notes,
                line.OriginalRequestLineId
            })
            .ToListAsync(cancellationToken);
        var transfer = await dbContext.StockTransfers.AsNoTracking()
            .SingleOrDefaultAsync(item => item.WmsRequestId == request.RequestId, cancellationToken);
        var transferDetails = new List<RequestTransferDetailResponse>();
        if (transfer is not null)
        {
            transferDetails = await (
                from detail in dbContext.StockTransferDetails.AsNoTracking()
                join line in dbContext.WmsRequestLines.AsNoTracking()
                    on detail.WmsRequestLineId equals (long?)line.RequestLineId
                join product in dbContext.Products.AsNoTracking() on detail.ProductId equals product.ProductId
                join unit in dbContext.Units.AsNoTracking() on detail.UnitId equals unit.UnitId
                join lot in dbContext.InventoryLots.AsNoTracking() on detail.LotId equals lot.LotId
                join sourceBin in dbContext.WarehouseBins.AsNoTracking() on detail.SourceBinId equals sourceBin.BinId
                join destinationBin in dbContext.WarehouseBins.AsNoTracking() on detail.DestinationBinId equals destinationBin.BinId
                where detail.TransferId == transfer.TransferId
                    && detail.WmsRequestId == request.RequestId
                orderby detail.TransferDetailId
                select new RequestTransferDetailResponse(
                    detail.TransferDetailId,
                    line.RequestLineId,
                    product.ProductId,
                    product.SKU,
                    product.ProductName,
                    unit.UnitId,
                    unit.UnitCode,
                    lot.LotId,
                    lot.LotCode,
                    sourceBin.BinId,
                    sourceBin.BinCode,
                    destinationBin.BinId,
                    destinationBin.BinCode,
                    detail.RequestedQuantity,
                    detail.ShippedQuantity,
                    detail.ReceivedQuantity,
                    detail.QcAcceptedQuantity,
                    detail.QcRejectedQuantity))
                .ToListAsync(cancellationToken);
        }
        var detailsByLine = transferDetails
            .GroupBy(item => item.RequestLineId)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var lines = lineRows.Select(line =>
        {
            var detailLines = detailsByLine.GetValueOrDefault(line.RequestLineId) ?? [];
            return new RequestLineResponse(
                line.RequestLineId,
                line.ProductId,
                line.SKU,
                line.ProductName,
                line.UnitId,
                line.UnitCode,
                line.UnitName,
                line.Quantity,
                line.ApprovedQuantity,
                detailLines.Length == 0 ? 0m : detailLines.Any(item => !item.ShippedQuantity.HasValue)
                    ? null
                    : detailLines.Sum(item => item.ShippedQuantity!.Value),
                detailLines.Sum(item => item.ReceivedQuantity),
                detailLines.Length == 0 ? 0m : detailLines.Any(item => !item.QcAcceptedQuantity.HasValue)
                    ? null
                    : detailLines.Sum(item => item.QcAcceptedQuantity!.Value),
                detailLines.Length == 0 ? 0m : detailLines.Any(item => !item.QcRejectedQuantity.HasValue)
                    ? null
                    : detailLines.Sum(item => item.QcRejectedQuantity!.Value),
                line.Notes,
                line.OriginalRequestLineId);
        }).ToArray();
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
        var transferResponse = transfer is null
            ? null
            : new RequestStockTransferResponse(
                transfer.TransferId,
                transfer.TransferNumber,
                transfer.Status,
                transferDetails);
        return new RequestDetailResponse(listItem, lines, history, transferResponse);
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
            request.OriginalRequestId,
            request.SourceAssignmentVersion);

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

    private async Task AddCentralManagerNotificationsAsync(
        string title,
        string message,
        WmsRequest request,
        CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var adminUserIds = await (
            from userRole in dbContext.UserRoles
            join role in dbContext.Roles on userRole.RoleId equals role.Id
            where role.Name == SystemRoles.Admin
            select userRole.UserId)
            .Distinct()
            .ToArrayAsync(cancellationToken);
        var managerUserIds = await (
            from assignment in dbContext.WarehouseEmployees
            join warehouse in dbContext.Warehouses on assignment.WarehouseId equals warehouse.WarehouseId
            join employee in dbContext.Employees on assignment.EmployeeId equals employee.EmployeeId
            join user in dbContext.ApplicationUsers on employee.EmployeeId equals user.EmployeeId
            where warehouse.WarehouseType == WarehouseTypes.Central
                && warehouse.IsActive
                && assignment.AssignmentRole == WarehouseAssignmentRoles.Manager
                && assignment.AssignedTo == null
                && assignment.AssignedFrom <= today
                && employee.IsActive
                && user.IsActive
            select user.Id)
            .Distinct()
            .ToListAsync(cancellationToken);
        foreach (var userId in managerUserIds.Where(userId => !adminUserIds.Contains(userId)))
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
        int? sourceAssignmentVersion = null,
        Guid? operationId = null,
        string? operationPayloadHash = null)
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
            OperationId = operationId,
            OperationPayloadHash = operationPayloadHash,
            CreatedAt = DateTime.UtcNow
        });
    }

    private async Task EnsureCanViewAsync(
        ClaimsPrincipal actor,
        WmsRequest request,
        CancellationToken cancellationToken)
    {
        if (IsAdmin(actor))
        {
            return;
        }
        var warehouseIds = GetWarehouseIds(actor);
        if ((request.RequesterWarehouseId.HasValue && warehouseIds.Contains(request.RequesterWarehouseId.Value))
            || (request.SourceWarehouseId.HasValue && warehouseIds.Contains(request.SourceWarehouseId.Value))
            || (request.DestinationWarehouseId.HasValue && warehouseIds.Contains(request.DestinationWarehouseId.Value)))
        {
            return;
        }
        if (await dbContext.WmsRequestHistory.AsNoTracking().AnyAsync(
                item => item.RequestId == request.RequestId
                    && item.WarehouseId.HasValue
                    && warehouseIds.Contains(item.WarehouseId.Value),
                cancellationToken))
        {
            return;
        }
        if (request.Status == WmsRequestStatuses.Pending
            && IsWarehouseTransferRequest(request)
            && (await GetActiveCentralManagerWarehouseIdsAsync(actor, cancellationToken)).Length > 0)
        {
            return;
        }
        throw Forbidden("The request is outside the current user's scope.");
    }

    private async Task<int?> EnsureCanReviewSupplyRequestAsync(
        ClaimsPrincipal actor,
        WmsRequest request,
        CancellationToken cancellationToken)
    {
        if (IsAdmin(actor))
        {
            return null;
        }
        if (request.RequesterUserId == GetUserId(actor))
        {
            throw Forbidden("Only an assigned central-warehouse manager who is not the requester can review this supply request.");
        }
        var warehouseIds = await GetActiveCentralManagerWarehouseIdsAsync(actor, cancellationToken);
        if (warehouseIds.Length == 0)
        {
            throw Forbidden("Only an assigned central-warehouse manager who is not the requester can review this supply request.");
        }
        return warehouseIds[0];
    }

    private async Task<int[]> GetActiveCentralManagerWarehouseIdsAsync(
        ClaimsPrincipal actor,
        CancellationToken cancellationToken)
    {
        var warehouseIds = actor.FindAll("warehouse_scope")
            .Select(claim => claim.Value.Split(':', 2))
            .Where(parts => parts.Length == 2
                && parts[1] == WarehouseAssignmentRoles.Manager
                && int.TryParse(parts[0], out _))
            .Select(parts => int.Parse(parts[0], CultureInfo.InvariantCulture))
            .Distinct()
            .ToArray();
        if (warehouseIds.Length == 0)
        {
            return [];
        }
        return await dbContext.Warehouses.AsNoTracking()
            .Where(item => warehouseIds.Contains(item.WarehouseId)
                && item.IsActive
                && item.WarehouseType == WarehouseTypes.Central)
            .Select(item => item.WarehouseId)
            .ToArrayAsync(cancellationToken);
    }

    private static void EnsureOwnerOrAdmin(ClaimsPrincipal actor, WmsRequest request)
    {
        if (!IsAdmin(actor)
            && (request.RequesterUserId != GetUserId(actor)
                || !request.RequesterWarehouseId.HasValue
                || !HasWarehouseRole(
                    actor,
                    request.RequesterWarehouseId.Value,
                    WarehouseAssignmentRoles.Manager,
                    WarehouseAssignmentRoles.Staff)))
        {
            throw Forbidden("Only the requester in their currently assigned warehouse or an administrator can perform this action.");
        }
    }

    private static void EnsureWarehouseRole(
        ClaimsPrincipal actor,
        int warehouseId,
        params string[] roles)
    {
        if (!HasWarehouseRole(actor, warehouseId, roles))
        {
            throw Forbidden("The action is outside the user's assigned warehouse role.");
        }
    }

    private static void EnsureAdmin(ClaimsPrincipal actor)
    {
        if (!IsAdmin(actor))
        {
            throw Forbidden("Administrator permission is required.");
        }
    }

    private static void EnsureAdminOrWarehouseManager(ClaimsPrincipal actor, int warehouseId)
    {
        if (!IsAdmin(actor)
            && !HasWarehouseRole(actor, warehouseId, WarehouseAssignmentRoles.Manager))
        {
            throw Forbidden("Only an administrator or the assigned warehouse manager can create a stock transfer.");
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
