using System.Security.Claims;
using CommercialWms.Api.Contracts.Requests;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class RequestsAndNotificationsTests
{
    [Fact]
    public async Task BranchInboundRequest_SubmissionNotifiesAdminAndDoesNotChangeStock()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        var service = new RequestsService(context);

        var created = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest(),
            CancellationToken.None);
        Assert.Equal(WmsRequestStatuses.Draft, created.Request.Status);
        Assert.Empty(await context.WmsNotifications.ToListAsync());
        Assert.Empty(await context.InventoryTransactions.ToListAsync());

        var submitted = await service.SubmitRequestAsync(
            BranchManager(),
            created.Request.RequestId,
            new RequestDecisionRequest { Comment = "Weekly replenishment" },
            CancellationToken.None);

        Assert.Equal(WmsRequestStatuses.Pending, submitted.Request.Status);
        Assert.Equal(new[] { "Created", "Submitted" }, submitted.History.Select(item => item.ActionName));
        var notification = await context.WmsNotifications.SingleAsync();
        Assert.Equal(1, notification.UserId);
        Assert.Equal(created.Request.RequestId, notification.RequestId);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
        Assert.Empty(await context.InventoryBalances.ToListAsync());
    }

    [Fact]
    public async Task BranchManager_CreatesTransferRequestForOwnBranchAndClientCannotChooseWarehouseRoute()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        var service = new RequestsService(context);

        var created = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest() with
            {
                RequestType = WmsRequestTypes.Transfer,
                SourceWarehouseId = 10,
                DestinationWarehouseId = 999
            },
            CancellationToken.None);

        Assert.Equal(WmsRequestTypes.Transfer, created.Request.RequestType);
        Assert.Equal(10, created.Request.RequesterWarehouseId);
        Assert.Null(created.Request.SourceWarehouseId);
        Assert.Equal(10, created.Request.DestinationWarehouseId);
        Assert.Equal(WmsRequestStatuses.Draft, created.Request.Status);
    }

    [Fact]
    public async Task CentralWarehouseManager_CanReviewPendingSupplyRequestWithinAssignedScope()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        AddCentralManager(context);
        await context.SaveChangesAsync();
        var service = new RequestsService(context);
        var created = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest(),
            CancellationToken.None);
        await service.SubmitRequestAsync(
            BranchManager(),
            created.Request.RequestId,
            new RequestDecisionRequest(),
            CancellationToken.None);
        Assert.Contains(
            await context.WmsNotifications.ToListAsync(),
            item => item.UserId == 3 && item.RequestId == created.Request.RequestId);

        var pendingForManager = await service.GetRequestsAsync(
            CentralManager(),
            WmsRequestStatuses.Pending,
            CancellationToken.None);
        Assert.Contains(pendingForManager, item => item.RequestId == created.Request.RequestId);
        await service.GetRequestAsync(CentralManager(), created.Request.RequestId, CancellationToken.None);

        var approved = await service.ApproveRequestAsync(
            CentralManager(),
            created.Request.RequestId,
            new RequestApprovalRequest { SourceWarehouseId = 11 },
            CancellationToken.None);

        Assert.Equal(WmsRequestStatuses.Approved, approved.Request.Status);
        Assert.Equal(11, approved.Request.SourceWarehouseId);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
    }

    [Fact]
    public async Task BranchRequester_CannotViewOrApproveAnotherBranchSupplyRequest()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        context.Warehouses.Add(Warehouse(12, WarehouseTypes.Branch));
        context.ApplicationUsers.Add(new ApplicationUser
        {
            Id = 4,
            UserName = "other-branch-manager",
            NormalizedUserName = "OTHER-BRANCH-MANAGER",
            EmployeeId = 22,
            IsActive = true
        });
        context.Employees.Add(Employee(22));
        context.WarehouseEmployees.Add(new WarehouseEmployee
        {
            WarehouseId = 12,
            EmployeeId = 22,
            AssignmentRole = WarehouseAssignmentRoles.Manager,
            AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
        });
        AddCentralManager(context);
        await context.SaveChangesAsync();
        var service = new RequestsService(context);
        var request = await service.CreateRequestAsync(
            OtherBranchManager(),
            CreateInboundRequest() with
            {
                RequesterWarehouseId = 12,
                DestinationWarehouseId = 12
            },
            CancellationToken.None);
        await service.SubmitRequestAsync(
            OtherBranchManager(),
            request.Request.RequestId,
            new RequestDecisionRequest(),
            CancellationToken.None);

        var getError = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.GetRequestAsync(BranchManager(), request.Request.RequestId, CancellationToken.None));
        var approveError = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.ApproveRequestAsync(
                BranchManager(),
                request.Request.RequestId,
                new RequestApprovalRequest { SourceWarehouseId = 11 },
                CancellationToken.None));

        Assert.Equal(StatusCodes.Status403Forbidden, getError.StatusCode);
        Assert.Equal(StatusCodes.Status403Forbidden, approveError.StatusCode);
    }

    [Fact]
    public async Task CentralWarehouseManager_CanRejectSupplyRequestOnlyWithReason()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        AddCentralManager(context);
        await context.SaveChangesAsync();
        var service = new RequestsService(context);
        var request = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest() with { RequestType = WmsRequestTypes.Transfer },
            CancellationToken.None);
        await service.SubmitRequestAsync(
            BranchManager(),
            request.Request.RequestId,
            new RequestDecisionRequest(),
            CancellationToken.None);

        var missingReason = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.RejectRequestAsync(
                CentralManager(),
                request.Request.RequestId,
                new RequestRejectionRequest { Reason = " " },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status400BadRequest, missingReason.StatusCode);

        var rejected = await service.RejectRequestAsync(
            CentralManager(),
            request.Request.RequestId,
            new RequestRejectionRequest { Reason = "Insufficient central stock" },
            CancellationToken.None);
        Assert.Equal(WmsRequestStatuses.Rejected, rejected.Request.Status);
        Assert.Contains(rejected.History, item =>
            item.ActionName == "Rejected" && item.Comment == "Insufficient central stock");
        await service.GetRequestAsync(CentralManager(), request.Request.RequestId, CancellationToken.None);
    }

    [Fact]
    public async Task SupplyTransfer_PartialFulfillmentAndOperationRetriesUpdateStockOnce()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        AddCentralManager(context);
        context.Employees.Add(Employee(23));
        context.WarehouseEmployees.Add(new WarehouseEmployee
        {
            WarehouseId = 10,
            EmployeeId = 23,
            AssignmentRole = WarehouseAssignmentRoles.QualityControl,
            AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
        });
        context.ApplicationUsers.Add(new ApplicationUser
        {
            Id = 6,
            UserName = "branch-staff",
            NormalizedUserName = "BRANCH-STAFF",
            EmployeeId = 24,
            IsActive = true
        });
        context.Employees.Add(Employee(24));
        context.WarehouseEmployees.Add(new WarehouseEmployee
        {
            WarehouseId = 10,
            EmployeeId = 24,
            AssignmentRole = WarehouseAssignmentRoles.Staff,
            AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
        });
        context.InventoryLots.Add(new InventoryLot
        {
            LotId = 1,
            LotCode = "LOT-1",
            ProductId = 6,
            ManufacturerId = 1,
            CountryId = 1
        });
        AddBin(context, 1, 11);
        AddBin(context, 2, 10);
        context.InventoryBalances.Add(new InventoryBalance
        {
            LotId = 1,
            BinId = 1,
            QuantityOnHand = 10,
            QuantityReserved = 2,
            UpdatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var service = new RequestsService(context);
        var request = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest() with { RequestType = WmsRequestTypes.Transfer },
            CancellationToken.None);
        await service.SubmitRequestAsync(
            BranchManager(),
            request.Request.RequestId,
            new RequestDecisionRequest(),
            CancellationToken.None);
        await service.ApproveRequestAsync(
            Administrator(),
            request.Request.RequestId,
            new RequestApprovalRequest { SourceWarehouseId = 11 },
            CancellationToken.None);
        await service.RespondToTransferAsync(
            SourceManager(),
            request.Request.RequestId,
            accept: true,
            reason: null,
            CancellationToken.None);
        await service.CreateStockTransferAsync(
            SourceManager(),
            request.Request.RequestId,
            TransferPayload(request),
            CancellationToken.None);

        Assert.Equal(10m, (await context.InventoryBalances.SingleAsync(item => item.BinId == 1)).QuantityReserved);
        var reservation = await context.StockReservations.SingleAsync();
        Assert.Equal(8m, reservation.ReservedQuantity);
        Assert.Equal("Active", reservation.Status);
        var transferDetailId = await context.StockTransferDetails
            .Select(item => item.TransferDetailId)
            .SingleAsync();
        var negativeShipment = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.ShipStockTransferAsync(
                SourceManager(),
                request.Request.RequestId,
                new StockTransferShipmentRequest
                {
                    OperationId = Guid.NewGuid(),
                    Details = [new StockTransferQuantityRequest { TransferDetailId = transferDetailId, Quantity = -1 }]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status400BadRequest, negativeShipment.StatusCode);
        var wrongWarehouseShip = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.ShipStockTransferAsync(
                BranchManager(),
                request.Request.RequestId,
                new StockTransferShipmentRequest
                {
                    OperationId = Guid.NewGuid(),
                    Details = [new StockTransferQuantityRequest { TransferDetailId = transferDetailId, Quantity = 1 }]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status403Forbidden, wrongWarehouseShip.StatusCode);
        var shipmentOne = new StockTransferShipmentRequest
        {
            OperationId = Guid.NewGuid(),
            Details = [new StockTransferQuantityRequest { TransferDetailId = transferDetailId, Quantity = 3 }]
        };
        var partial = await service.ShipStockTransferAsync(
            SourceManager(),
            request.Request.RequestId,
            shipmentOne,
            CancellationToken.None);
        Assert.Equal(WmsRequestStatuses.PartiallyFulfilled, partial.Request.Status);
        Assert.Equal(7m, (await context.InventoryBalances.SingleAsync(item => item.BinId == 1)).QuantityOnHand);
        Assert.Equal(7m, (await context.InventoryBalances.SingleAsync(item => item.BinId == 1)).QuantityReserved);
        Assert.Equal(5m, (await context.StockReservations.SingleAsync()).ReservedQuantity);
        var negativeReceipt = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.ReceiveStockTransferAsync(
                BranchManager(),
                request.Request.RequestId,
                new StockTransferReceiptRequest
                {
                    OperationId = Guid.NewGuid(),
                    Details = [new StockTransferQuantityRequest { TransferDetailId = transferDetailId, Quantity = -1 }]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status400BadRequest, negativeReceipt.StatusCode);
        var overShipment = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.ShipStockTransferAsync(
                SourceManager(),
                request.Request.RequestId,
                new StockTransferShipmentRequest
                {
                    OperationId = Guid.NewGuid(),
                    Details = [new StockTransferQuantityRequest { TransferDetailId = transferDetailId, Quantity = 6 }]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status409Conflict, overShipment.StatusCode);
        await service.ShipStockTransferAsync(
            SourceManager(),
            request.Request.RequestId,
            shipmentOne,
            CancellationToken.None);
        Assert.Equal(7m, (await context.InventoryBalances.SingleAsync(item => item.BinId == 1)).QuantityOnHand);
        Assert.Equal(7m, (await context.InventoryBalances.SingleAsync(item => item.BinId == 1)).QuantityReserved);
        Assert.Single(await context.InventoryTransactions
            .Where(item => item.TransactionType == "TransferOut")
            .ToListAsync());
        var reusedOperationId = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.ShipStockTransferAsync(
                SourceManager(),
                request.Request.RequestId,
                shipmentOne with
                {
                    Details = [new StockTransferQuantityRequest { TransferDetailId = transferDetailId, Quantity = 2 }]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status409Conflict, reusedOperationId.StatusCode);

        var receiptOne = new StockTransferReceiptRequest
        {
            OperationId = Guid.NewGuid(),
            Details = [new StockTransferQuantityRequest { TransferDetailId = transferDetailId, Quantity = 2 }]
        };
        var received = await service.ReceiveStockTransferAsync(
            BranchManager(),
            request.Request.RequestId,
            receiptOne,
            CancellationToken.None);
        Assert.Equal(WmsRequestStatuses.PartiallyReceived, received.Request.Status);
        var wrongWarehouseReceive = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.ReceiveStockTransferAsync(
                SourceManager(),
                request.Request.RequestId,
                new StockTransferReceiptRequest
                {
                    OperationId = Guid.NewGuid(),
                    Details = [new StockTransferQuantityRequest { TransferDetailId = transferDetailId, Quantity = 1 }]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status403Forbidden, wrongWarehouseReceive.StatusCode);
        await service.ReceiveStockTransferAsync(
            BranchManager(),
            request.Request.RequestId,
            receiptOne,
            CancellationToken.None);
        Assert.Equal(0m, await context.InventoryBalances
            .Where(item => item.BinId == 2)
            .Select(item => item.QuantityOnHand)
            .SingleOrDefaultAsync());

        var qcOne = new StockTransferQualityRequest
        {
            OperationId = Guid.NewGuid(),
            Details =
            [
                new StockTransferQualityDetailRequest
                {
                    TransferDetailId = transferDetailId,
                    QcAcceptedQuantity = 1,
                    QcRejectedQuantity = 1
                }
            ]
        };
        var negativeQuality = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.RecordStockTransferQualityAsync(
                QualityControl(),
                request.Request.RequestId,
                qcOne with
                {
                    OperationId = Guid.NewGuid(),
                    Details =
                    [
                        new StockTransferQualityDetailRequest
                        {
                            TransferDetailId = transferDetailId,
                            QcAcceptedQuantity = -1,
                            QcRejectedQuantity = 0
                        }
                    ]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status400BadRequest, negativeQuality.StatusCode);
        var wrongQcRole = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.RecordStockTransferQualityAsync(
                BranchStaff(),
                request.Request.RequestId,
                qcOne with { OperationId = Guid.NewGuid() },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status403Forbidden, wrongQcRole.StatusCode);
        await service.RecordStockTransferQualityAsync(
            QualityControl(),
            request.Request.RequestId,
            qcOne,
            CancellationToken.None);
        await service.RecordStockTransferQualityAsync(
            QualityControl(),
            request.Request.RequestId,
            qcOne,
            CancellationToken.None);
        Assert.Equal(1m, (await context.InventoryBalances.SingleAsync(item => item.BinId == 2)).QuantityOnHand);
        Assert.Single(await context.InventoryTransactions
            .Where(item => item.TransactionType == "TransferIn")
            .ToListAsync());
        var qcOverReceipt = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.RecordStockTransferQualityAsync(
                QualityControl(),
                request.Request.RequestId,
                new StockTransferQualityRequest
                {
                    OperationId = Guid.NewGuid(),
                    Details =
                    [
                        new StockTransferQualityDetailRequest
                        {
                            TransferDetailId = transferDetailId,
                            QcAcceptedQuantity = 1
                        }
                    ]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status409Conflict, qcOverReceipt.StatusCode);

        var shipmentTwo = new StockTransferShipmentRequest
        {
            OperationId = Guid.NewGuid(),
            Details = [new StockTransferQuantityRequest { TransferDetailId = transferDetailId, Quantity = 5 }]
        };
        await service.ShipStockTransferAsync(
            SourceManager(),
            request.Request.RequestId,
            shipmentTwo,
            CancellationToken.None);
        Assert.Equal(2m, (await context.InventoryBalances.SingleAsync(item => item.BinId == 1)).QuantityOnHand);
        Assert.Equal(2m, (await context.InventoryBalances.SingleAsync(item => item.BinId == 1)).QuantityReserved);

        await service.ReceiveStockTransferAsync(
            BranchManager(),
            request.Request.RequestId,
            new StockTransferReceiptRequest
            {
                OperationId = Guid.NewGuid(),
                Details = [new StockTransferQuantityRequest { TransferDetailId = transferDetailId, Quantity = 6 }]
            },
            CancellationToken.None);
        var finalQuality = new StockTransferQualityRequest
        {
            OperationId = Guid.NewGuid(),
            Details =
            [
                new StockTransferQualityDetailRequest
                {
                    TransferDetailId = transferDetailId,
                    QcAcceptedQuantity = 2,
                    QcRejectedQuantity = 4
                }
            ]
        };
        var completed = await service.RecordStockTransferQualityAsync(
            QualityControl(),
            request.Request.RequestId,
            finalQuality,
            CancellationToken.None);
        Assert.Equal(WmsRequestStatuses.Completed, completed.Request.Status);
        Assert.Equal("Completed", completed.StockTransfer?.Status);
        Assert.Equal(3m, (await context.InventoryBalances.SingleAsync(item => item.BinId == 2)).QuantityOnHand);
        await service.RecordStockTransferQualityAsync(
            QualityControl(),
            request.Request.RequestId,
            finalQuality,
            CancellationToken.None);
        Assert.Equal(3m, (await context.InventoryBalances.SingleAsync(item => item.BinId == 2)).QuantityOnHand);
        Assert.Equal(-8m, await context.InventoryTransactions
            .Where(item => item.TransactionType == "TransferOut")
            .SumAsync(item => item.QuantityChange));
        Assert.Equal(3m, await context.InventoryTransactions
            .Where(item => item.TransactionType == "TransferIn")
            .SumAsync(item => item.QuantityChange));
        var completedReservation = await context.StockReservations.SingleAsync();
        Assert.Equal(0m, completedReservation.ReservedQuantity);
        Assert.Equal("Fulfilled", completedReservation.Status);

        var transferHistory = await context.WmsRequestHistory
            .Where(item => item.RequestId == request.Request.RequestId)
            .ToListAsync();
        var createdHistory = Assert.Single(transferHistory, item => item.ActionName == "StockTransferCreated");
        Assert.Equal(3, createdHistory.UserId);
        Assert.Equal(11, createdHistory.WarehouseId);
        var shipmentHistory = transferHistory.Where(item => item.ActionName == "ShipmentConfirmed").ToList();
        Assert.Equal(2, shipmentHistory.Count);
        Assert.All(shipmentHistory, item =>
        {
            Assert.Equal(3, item.UserId);
            Assert.Equal(11, item.WarehouseId);
        });
        var receiptHistory = transferHistory.Where(item => item.ActionName == "ReceiptConfirmed").ToList();
        Assert.Equal(2, receiptHistory.Count);
        Assert.All(receiptHistory, item =>
        {
            Assert.Equal(2, item.UserId);
            Assert.Equal(10, item.WarehouseId);
        });
        var qualityHistory = transferHistory.Where(item => item.ActionName == "QualityRecorded").ToList();
        Assert.Equal(2, qualityHistory.Count);
        Assert.All(qualityHistory, item =>
        {
            Assert.Equal(5, item.UserId);
            Assert.Equal(10, item.WarehouseId);
        });
        var progressHistory = transferHistory.Where(item => item.ActionName == "FulfillmentStatusChanged").ToList();
        Assert.Equal(3, progressHistory.Count);
        Assert.Contains(progressHistory, item =>
            item.ToStatus == WmsRequestStatuses.PartiallyFulfilled
            && item.UserId == 3
            && item.WarehouseId == 11);
        Assert.Contains(progressHistory, item =>
            item.ToStatus == WmsRequestStatuses.PartiallyReceived
            && item.UserId == 2
            && item.WarehouseId == 10);
        Assert.Contains(progressHistory, item =>
            item.ToStatus == WmsRequestStatuses.Completed
            && item.UserId == 5
            && item.WarehouseId == 10);
    }

    [Fact]
    public async Task ChildRequestLine_PreservesOriginalRequestProductAndUnit()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        var service = new RequestsService(context);
        var original = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest(),
            CancellationToken.None);

        var child = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest() with
            {
                OriginalRequestId = original.Request.RequestId,
                Lines =
                [
                    new RequestLineCreateRequest
                    {
                        OriginalRequestLineId = original.Lines.Single().RequestLineId,
                        ProductId = 6,
                        UnitId = 5,
                        Quantity = 3
                    }
                ]
            },
            CancellationToken.None);

        var childLine = await context.WmsRequestLines.SingleAsync(item => item.RequestId == child.Request.RequestId);
        Assert.Equal(original.Request.RequestId, childLine.OriginalRequestId);
        Assert.Equal(original.Lines.Single().RequestLineId, childLine.OriginalRequestLineId);
        Assert.Equal(original.Lines.Single().ProductId, childLine.ProductId);
        Assert.Equal(original.Lines.Single().UnitId, childLine.UnitId);
        Assert.Equal(3m, childLine.Quantity);
    }

    [Fact]
    public async Task ChildRequestLine_RejectsCrossRequestLineAndChangedUnit()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        context.Units.Add(new Unit
        {
            UnitId = 6,
            UnitCode = "BOX",
            UnitName = "Box",
            IsActive = true
        });
        context.ProductUnits.Add(new ProductUnit
        {
            ProductUnitId = 8,
            ProductId = 6,
            UnitId = 6,
            ConversionToBase = 12,
            IsBaseUnit = false
        });
        context.Products.Add(new Product
        {
            ProductId = 7,
            SKU = "SKU-7",
            ProductName = "Product 7",
            CategoryId = 1,
            IsActive = true
        });
        context.ProductUnits.Add(new ProductUnit
        {
            ProductUnitId = 9,
            ProductId = 7,
            UnitId = 5,
            ConversionToBase = 1,
            IsBaseUnit = true
        });
        await context.SaveChangesAsync();
        var service = new RequestsService(context);
        var original = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest(),
            CancellationToken.None);
        var unrelated = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest(),
            CancellationToken.None);

        var crossRequest = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.CreateRequestAsync(
                BranchManager(),
                CreateInboundRequest() with
                {
                    OriginalRequestId = original.Request.RequestId,
                    Lines =
                    [
                        new RequestLineCreateRequest
                        {
                            OriginalRequestLineId = unrelated.Lines.Single().RequestLineId,
                            ProductId = 6,
                            UnitId = 5,
                            Quantity = 1
                        }
                    ]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status400BadRequest, crossRequest.StatusCode);

        var changedUnit = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.CreateRequestAsync(
                BranchManager(),
                CreateInboundRequest() with
                {
                    OriginalRequestId = original.Request.RequestId,
                    Lines =
                    [
                        new RequestLineCreateRequest
                        {
                            OriginalRequestLineId = original.Lines.Single().RequestLineId,
                            ProductId = 6,
                            UnitId = 6,
                            Quantity = 1
                        }
                    ]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status400BadRequest, changedUnit.StatusCode);

        var changedProduct = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.CreateRequestAsync(
                BranchManager(),
                CreateInboundRequest() with
                {
                    OriginalRequestId = original.Request.RequestId,
                    Lines =
                    [
                        new RequestLineCreateRequest
                        {
                            OriginalRequestLineId = original.Lines.Single().RequestLineId,
                            ProductId = 7,
                            UnitId = 5,
                            Quantity = 1
                        }
                    ]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status400BadRequest, changedProduct.StatusCode);
    }

    [Fact]
    public async Task StockTransferRequiresAdminApprovalAndCurrentSourceAcceptance()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        context.Warehouses.Add(Warehouse(11, WarehouseTypes.Central));
        context.Employees.Add(Employee(21));
        context.WarehouseEmployees.Add(new WarehouseEmployee
        {
            WarehouseId = 11,
            EmployeeId = 21,
            AssignmentRole = WarehouseAssignmentRoles.Manager,
            AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
        });
        context.InventoryLots.Add(new InventoryLot
        {
            LotId = 1,
            LotCode = "LOT-1",
            ProductId = 6,
            ManufacturerId = 1,
            CountryId = 1
        });
        context.InventoryLots.Add(new InventoryLot
        {
            LotId = 2,
            LotCode = "LOT-2",
            ProductId = 6,
            ManufacturerId = 1,
            CountryId = 1
        });
        AddBin(context, 1, 11);
        AddBin(context, 2, 10);
        AddBin(context, 3, 11);
        context.WarehouseBins.Local.Single(item => item.BinId == 3).IsActive = false;
        AddBin(context, 4, 10);
        context.WarehouseBins.Local.Single(item => item.BinId == 4).IsActive = false;
        context.InventoryBalances.AddRange(
            new InventoryBalance
            {
                LotId = 1,
                BinId = 1,
                QuantityOnHand = 60,
                QuantityReserved = 0,
                UpdatedAt = DateTime.UtcNow
            },
            new InventoryBalance
            {
                LotId = 2,
                BinId = 1,
                QuantityOnHand = 39,
                QuantityReserved = 0,
                UpdatedAt = DateTime.UtcNow
            });
        await context.SaveChangesAsync();

        var service = new RequestsService(context);
        var request = await service.CreateRequestAsync(
            Administrator(),
            new RequestCreateRequest
            {
                RequestType = WmsRequestTypes.Transfer,
                SourceWarehouseId = 11,
                DestinationWarehouseId = 10,
                Reason = "Internal transfer",
                Lines = [new RequestLineCreateRequest { ProductId = 6, UnitId = 5, Quantity = 100 }]
            },
            CancellationToken.None);
        await service.SubmitRequestAsync(
            Administrator(),
            request.Request.RequestId,
            new RequestDecisionRequest(),
            CancellationToken.None);
        await service.ApproveRequestAsync(
            Administrator(),
            request.Request.RequestId,
            new RequestApprovalRequest { SourceWarehouseId = 11 },
            CancellationToken.None);

        await Assert.ThrowsAsync<RequestOperationException>(() => service.CreateStockTransferAsync(
            Administrator(),
            request.Request.RequestId,
            TransferPayload(request),
            CancellationToken.None));
        Assert.Empty(await context.StockTransfers.ToListAsync());

        await service.RespondToTransferAsync(
            SourceManager(),
            request.Request.RequestId,
            accept: true,
            reason: null,
            CancellationToken.None);
        var sourceManagerOptions = await service.GetStockTransferAllocationOptionsAsync(
            SourceManager(),
            request.Request.RequestId,
            CancellationToken.None);
        Assert.Equal(11, sourceManagerOptions.SourceWarehouseId);
        Assert.Equal(10, sourceManagerOptions.DestinationWarehouseId);
        Assert.Equal(new[] { 2 }, sourceManagerOptions.DestinationBins.Select(item => item.BinId));
        var adminOptions = await service.GetStockTransferAllocationOptionsAsync(
            Administrator(),
            request.Request.RequestId,
            CancellationToken.None);
        Assert.Equal(sourceManagerOptions.DestinationBins, adminOptions.DestinationBins);

        foreach (var unauthorizedActor in new[]
                 {
                     BranchManager(),
                     OtherBranchManager(),
                     new ClaimsPrincipal(User(
                         7,
                         new Claim("employee_id", "25"),
                         new Claim("warehouse_scope", "11:Staff"))),
                     new ClaimsPrincipal(User(
                         8,
                         new Claim("employee_id", "26"),
                         new Claim("warehouse_scope", "11:QualityControl")))
                 })
        {
            var optionsDenied = await Assert.ThrowsAsync<RequestOperationException>(() =>
                service.GetStockTransferAllocationOptionsAsync(
                    unauthorizedActor,
                    request.Request.RequestId,
                    CancellationToken.None));
            Assert.Equal(StatusCodes.Status403Forbidden, optionsDenied.StatusCode);

            var createDenied = await Assert.ThrowsAsync<RequestOperationException>(() =>
                service.CreateStockTransferAsync(
                    unauthorizedActor,
                    request.Request.RequestId,
                    TransferPayload(request),
                    CancellationToken.None));
            Assert.Equal(StatusCodes.Status403Forbidden, createDenied.StatusCode);
        }

        var invalidLot = TransferPayload(request) with
        {
            Details =
            [
                new StockTransferDetailCreateRequest
                {
                    RequestLineId = request.Lines.Single().RequestLineId,
                    LotId = 999,
                    SourceBinId = 1,
                    DestinationBinId = 2,
                    Quantity = 100
                }
            ]
        };
        await Assert.ThrowsAsync<RequestOperationException>(() => service.CreateStockTransferAsync(
            Administrator(),
            request.Request.RequestId,
            invalidLot,
            CancellationToken.None));
        Assert.Empty(await context.StockTransfers.ToListAsync());
        foreach (var invalidBins in new[]
                 {
                     (Source: 999, Destination: 2),
                     (Source: 1, Destination: 999),
                     (Source: 2, Destination: 2),
                     (Source: 3, Destination: 2),
                     (Source: 1, Destination: 4)
                 })
        {
            var invalidBinPayload = TransferPayload(request) with
            {
                Details =
                [
                    new StockTransferDetailCreateRequest
                    {
                        RequestLineId = request.Lines.Single().RequestLineId,
                        LotId = 1,
                        SourceBinId = invalidBins.Source,
                        DestinationBinId = invalidBins.Destination,
                        Quantity = 100
                    }
                ]
            };
            await Assert.ThrowsAsync<RequestOperationException>(() => service.CreateStockTransferAsync(
                Administrator(),
                request.Request.RequestId,
                invalidBinPayload,
                CancellationToken.None));
        }
        Assert.Empty(await context.StockTransfers.ToListAsync());
        var overQuantity = TransferPayload(request) with
        {
            Details =
            [
                new StockTransferDetailCreateRequest
                {
                    RequestLineId = request.Lines.Single().RequestLineId,
                    LotId = 1,
                    SourceBinId = 1,
                    DestinationBinId = 2,
                    Quantity = 60
                },
                new StockTransferDetailCreateRequest
                {
                    RequestLineId = request.Lines.Single().RequestLineId,
                    LotId = 2,
                    SourceBinId = 1,
                    DestinationBinId = 2,
                    Quantity = 41
                }
            ]
        };
        await Assert.ThrowsAsync<RequestOperationException>(() => service.CreateStockTransferAsync(
            Administrator(),
            request.Request.RequestId,
            overQuantity,
            CancellationToken.None));
        Assert.Empty(await context.StockTransfers.ToListAsync());

        var splitPayload = TransferPayload(request) with
        {
            Details =
            [
                new StockTransferDetailCreateRequest
                {
                    RequestLineId = request.Lines.Single().RequestLineId,
                    LotId = 1,
                    SourceBinId = 1,
                    DestinationBinId = 2,
                    Quantity = 60
                },
                new StockTransferDetailCreateRequest
                {
                    RequestLineId = request.Lines.Single().RequestLineId,
                    LotId = 2,
                    SourceBinId = 1,
                    DestinationBinId = 2,
                    Quantity = 40
                }
            ]
        };
        var insufficientStock = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.CreateStockTransferAsync(
                SourceManager(),
                request.Request.RequestId,
                splitPayload,
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status409Conflict, insufficientStock.StatusCode);
        Assert.Empty(await context.StockTransfers.ToListAsync());
        Assert.Empty(await context.StockReservations.ToListAsync());
        Assert.All(await context.InventoryBalances.ToListAsync(), item => Assert.Equal(0m, item.QuantityReserved));
        var secondLotBalance = await context.InventoryBalances.SingleAsync(item => item.LotId == 2);
        secondLotBalance.QuantityOnHand = 40;
        await context.SaveChangesAsync();

        var transfer = await service.CreateStockTransferAsync(
            SourceManager(),
            request.Request.RequestId,
            splitPayload,
            CancellationToken.None);

        var details = await context.StockTransferDetails.OrderBy(item => item.LotId).ToListAsync();
        Assert.Equal(StockTransferLineageKinds.Request, (await context.StockTransfers.SingleAsync()).LineageKind);
        Assert.Equal(2, details.Count);
        Assert.All(details, detail =>
        {
            Assert.Equal(request.Request.RequestId, detail.WmsRequestId);
            Assert.Equal(request.Lines.Single().RequestLineId, detail.WmsRequestLineId);
            Assert.Equal(5, detail.UnitId);
            Assert.Equal(0m, detail.ReceivedQuantity);
            Assert.Equal(transfer.TransferId, detail.TransferId);
        });
        Assert.Equal(new[] { 1L, 2L }, details.Select(item => item.LotId));
        Assert.Equal(new[] { 60m, 40m }, details.Select(item => item.RequestedQuantity));
        Assert.Equal(100m, details.Sum(item => item.RequestedQuantity));
        Assert.Equal(new[] { 60m, 40m }, await context.StockReservations
            .OrderBy(item => item.LotId)
            .Select(item => item.ReservedQuantity)
            .ToArrayAsync());
        Assert.All(await context.StockReservations.ToListAsync(), item =>
        {
            Assert.Equal(transfer.TransferId, context.StockTransferDetails
                .Single(detail => detail.TransferDetailId == item.StockTransferDetailId)
                .TransferId);
            Assert.Equal("Active", item.Status);
        });
        Assert.Equal(60m, (await context.InventoryBalances.SingleAsync(item => item.LotId == 1)).QuantityReserved);
        Assert.Equal(40m, (await context.InventoryBalances.SingleAsync(item => item.LotId == 2)).QuantityReserved);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
    }

    [Fact]
    public async Task LegacyTransferUnknownQuantitiesAreReturnedAsUnknownAndBlockFurtherFulfillment()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        context.Warehouses.Add(Warehouse(11, WarehouseTypes.Central));
        context.Employees.Add(Employee(21));
        context.WarehouseEmployees.Add(new WarehouseEmployee
        {
            WarehouseId = 11,
            EmployeeId = 21,
            AssignmentRole = WarehouseAssignmentRoles.Manager,
            AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
        });
        context.InventoryLots.Add(new InventoryLot
        {
            LotId = 1,
            LotCode = "LOT-1",
            ProductId = 6,
            ManufacturerId = 1,
            CountryId = 1
        });
        AddBin(context, 1, 11);
        AddBin(context, 2, 10);
        context.InventoryBalances.Add(new InventoryBalance
        {
            LotId = 1,
            BinId = 1,
            QuantityOnHand = 100,
            QuantityReserved = 0,
            UpdatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();

        var service = new RequestsService(context);
        var request = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest() with { RequestType = WmsRequestTypes.Transfer },
            CancellationToken.None);
        await service.SubmitRequestAsync(
            BranchManager(),
            request.Request.RequestId,
            new RequestDecisionRequest(),
            CancellationToken.None);
        await service.ApproveRequestAsync(
            Administrator(),
            request.Request.RequestId,
            new RequestApprovalRequest { SourceWarehouseId = 11 },
            CancellationToken.None);
        await service.RespondToTransferAsync(
            SourceManager(),
            request.Request.RequestId,
            accept: true,
            reason: null,
            CancellationToken.None);

        await service.CreateStockTransferAsync(
            Administrator(),
            request.Request.RequestId,
            TransferPayload(request),
            CancellationToken.None);

        var legacyDetail = await context.StockTransferDetails.SingleAsync();
        legacyDetail.ShippedQuantity = null;
        legacyDetail.QcAcceptedQuantity = null;
        legacyDetail.QcRejectedQuantity = null;
        await context.SaveChangesAsync();

        var detail = await service.GetRequestAsync(
            BranchManager(),
            request.Request.RequestId,
            CancellationToken.None);
        var line = Assert.Single(detail.Lines);
        Assert.Null(line.ShippedQuantity);
        Assert.Null(line.QcAcceptedQuantity);
        Assert.Null(line.QcRejectedQuantity);

        var blockedShipment = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.ShipStockTransferAsync(
                SourceManager(),
                request.Request.RequestId,
                new StockTransferShipmentRequest
                {
                    OperationId = Guid.NewGuid(),
                    Details =
                    [
                        new StockTransferQuantityRequest
                        {
                            TransferDetailId = legacyDetail.TransferDetailId,
                            Quantity = 1
                        }
                    ]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status409Conflict, blockedShipment.StatusCode);

        legacyDetail.ShippedQuantity = 0;
        legacyDetail.QcAcceptedQuantity = 0;
        legacyDetail.QcRejectedQuantity = 0;
        var sourceBalance = await context.InventoryBalances.SingleAsync(item => item.BinId == 1);
        sourceBalance.QuantityReserved = 0;
        context.StockReservations.RemoveRange(await context.StockReservations.ToListAsync());
        await context.SaveChangesAsync();

        var unreservedLegacyShipment = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.ShipStockTransferAsync(
                SourceManager(),
                request.Request.RequestId,
                new StockTransferShipmentRequest
                {
                    OperationId = Guid.NewGuid(),
                    Details =
                    [
                        new StockTransferQuantityRequest
                        {
                            TransferDetailId = legacyDetail.TransferDetailId,
                            Quantity = 1
                        }
                    ]
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status409Conflict, unreservedLegacyShipment.StatusCode);
    }

    [Fact]
    public async Task BranchSupplyRequestCannotBeReassignedToAnotherBranchSource()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        context.Warehouses.AddRange(
            Warehouse(11, WarehouseTypes.Central),
            Warehouse(12, WarehouseTypes.Branch));
        await context.SaveChangesAsync();
        var service = new RequestsService(context);
        var request = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest() with { RequestType = WmsRequestTypes.Transfer },
            CancellationToken.None);
        await service.SubmitRequestAsync(
            BranchManager(),
            request.Request.RequestId,
            new RequestDecisionRequest(),
            CancellationToken.None);
        await service.ApproveRequestAsync(
            Administrator(),
            request.Request.RequestId,
            new RequestApprovalRequest { SourceWarehouseId = 11 },
            CancellationToken.None);
        await service.RespondToTransferAsync(
            SourceManager(),
            request.Request.RequestId,
            accept: false,
            reason: "Source cannot fulfill",
            CancellationToken.None);

        var reassignment = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.ChangeTransferSourceAsync(
                Administrator(),
                request.Request.RequestId,
                new RequestTransferSourceUpdateRequest
                {
                    SourceWarehouseId = 12,
                    Reason = "Try another branch"
                },
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status400BadRequest, reassignment.StatusCode);
    }

    [Fact]
    public async Task ApproveInboundRequest_RequiresAdminAndDoesNotPostInventory()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        context.Warehouses.Add(Warehouse(11, WarehouseTypes.Central));
        await context.SaveChangesAsync();
        var service = new RequestsService(context);
        var created = await service.CreateRequestAsync(
            BranchManager(),
            CreateInboundRequest(),
            CancellationToken.None);
        await service.SubmitRequestAsync(
            BranchManager(),
            created.Request.RequestId,
            new RequestDecisionRequest(),
            CancellationToken.None);

        var approved = await service.ApproveRequestAsync(
            Administrator(),
            created.Request.RequestId,
            new RequestApprovalRequest
            {
                SourceWarehouseId = 11,
                Comment = "Supply approved"
            },
            CancellationToken.None);

        Assert.Equal(WmsRequestStatuses.Approved, approved.Request.Status);
        Assert.Equal(11, approved.Request.SourceWarehouseId);
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
        Assert.Empty(await context.InventoryBalances.ToListAsync());
    }

    [Fact]
    public async Task TransferSourceCanRejectWithReasonAndAdminCanReassignSource()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        context.Warehouses.AddRange(
            Warehouse(11, WarehouseTypes.Central),
            Warehouse(12, WarehouseTypes.Branch));
        await context.SaveChangesAsync();
        var service = new RequestsService(context);
        var created = await service.CreateRequestAsync(
            Administrator(),
            new RequestCreateRequest
            {
                RequestType = WmsRequestTypes.Transfer,
                SourceWarehouseId = 10,
                DestinationWarehouseId = 11,
                Reason = "Move available stock",
                Lines =
                [
                    new RequestLineCreateRequest { ProductId = 6, UnitId = 5, Quantity = 3 }
                ]
            },
            CancellationToken.None);
        await service.SubmitRequestAsync(
            Administrator(),
            created.Request.RequestId,
            new RequestDecisionRequest(),
            CancellationToken.None);
        var prematureSourceResponse = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.RespondToTransferAsync(
                BranchManager(),
                created.Request.RequestId,
                accept: true,
                reason: null,
                CancellationToken.None));
        Assert.Equal(StatusCodes.Status409Conflict, prematureSourceResponse.StatusCode);
        await service.ApproveRequestAsync(
            Administrator(),
            created.Request.RequestId,
            new RequestApprovalRequest { SourceWarehouseId = 10 },
            CancellationToken.None);

        var rejected = await service.RespondToTransferAsync(
            BranchManager(),
            created.Request.RequestId,
            accept: false,
            reason: "Source warehouse needs this stock",
            CancellationToken.None);
        Assert.Equal(WmsRequestStatuses.Approved, rejected.Request.Status);
        Assert.Equal(1, (await context.WmsRequests.SingleAsync()).ApprovedByUserId);

        var reassigned = await service.ChangeTransferSourceAsync(
            Administrator(),
            created.Request.RequestId,
            new RequestTransferSourceUpdateRequest
            {
                SourceWarehouseId = 12,
                Reason = "Choose another source"
            },
            CancellationToken.None);

        Assert.Equal(WmsRequestStatuses.Approved, reassigned.Request.Status);
        Assert.Equal(12, reassigned.Request.SourceWarehouseId);
        Assert.Equal(1, (await context.WmsRequests.SingleAsync()).SourceAssignmentVersion);
        Assert.DoesNotContain(
            reassigned.History,
            item => item.ActionName == "SourceAccepted" && item.SourceAssignmentVersion == 1);
        Assert.Contains(reassigned.History, item => item.ActionName == "SourceChanged");
        await Assert.ThrowsAsync<RequestOperationException>(() => service.CreateStockTransferAsync(
            Administrator(),
            created.Request.RequestId,
            TransferPayload(reassigned),
            CancellationToken.None));
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
    }

    [Fact]
    public async Task MarkRead_CannotUpdateAnotherUsersNotification()
    {
        await using var context = await CreateContextAsync();
        context.WmsNotifications.Add(new WmsNotification
        {
            NotificationId = 8,
            UserId = 1,
            Title = "Private",
            Message = "Only for user 1",
            Link = "/requests/1",
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
        var controller = new NotificationsController(context);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(User(2)) }
        };

        var result = await controller.MarkRead(8, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
        Assert.Null((await context.WmsNotifications.SingleAsync()).ReadAt);
    }

    private static async Task<CommercialWmsDbContext> CreateContextAsync()
    {
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseInMemoryDatabase($"RequestTests-{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var context = new CommercialWmsDbContext(options);
        await context.Database.EnsureCreatedAsync();
        return context;
    }

    private static async Task SeedRequestContextAsync(CommercialWmsDbContext context)
    {
        context.ApplicationUsers.AddRange(
            new ApplicationUser
            {
                Id = 1,
                UserName = "admin",
                NormalizedUserName = "ADMIN",
                IsActive = true
            },
            new ApplicationUser
            {
                Id = 2,
                UserName = "branch-manager",
                NormalizedUserName = "BRANCH-MANAGER",
                EmployeeId = 20,
                IsActive = true
            },
            new ApplicationUser
            {
                Id = 3,
                UserName = "central-manager",
                NormalizedUserName = "CENTRAL-MANAGER",
                EmployeeId = 21,
                IsActive = true
            },
            new ApplicationUser
            {
                Id = 5,
                UserName = "quality-control",
                NormalizedUserName = "QUALITY-CONTROL",
                EmployeeId = 23,
                IsActive = true
            });
        context.UserRoles.Add(new IdentityUserRole<int> { UserId = 1, RoleId = 1 });
        context.Employees.Add(Employee(20));
        context.Warehouses.Add(Warehouse(10, WarehouseTypes.Branch));
        context.ProductCategories.Add(new ProductCategory
        {
            CategoryId = 1,
            CategoryCode = "CAT-1",
            CategoryName = "Category 1",
            IsActive = true
        });
        context.Units.Add(new Unit
        {
            UnitId = 5,
            UnitCode = "EA",
            UnitName = "Each",
            IsActive = true
        });
        context.Products.Add(new Product
        {
            ProductId = 6,
            SKU = "SKU-6",
            ProductName = "Product 6",
            CategoryId = 1,
            IsActive = true
        });
        context.ProductUnits.Add(new ProductUnit
        {
            ProductUnitId = 7,
            ProductId = 6,
            UnitId = 5,
            ConversionToBase = 1,
            IsBaseUnit = true
        });
        context.WarehouseEmployees.Add(new WarehouseEmployee
        {
            WarehouseId = 10,
            EmployeeId = 20,
            AssignmentRole = WarehouseAssignmentRoles.Manager,
            AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
        });
        await context.SaveChangesAsync();
    }

    private static RequestCreateRequest CreateInboundRequest() => new()
    {
        RequestType = WmsRequestTypes.Inbound,
        RequesterWarehouseId = 10,
        Reason = "Branch stock replenishment",
        Lines =
        [
            new RequestLineCreateRequest { ProductId = 6, UnitId = 5, Quantity = 8 }
        ]
    };

    private static StockTransferCreateRequest TransferPayload(RequestDetailResponse request) => new()
    {
        Details =
        [
            new StockTransferDetailCreateRequest
            {
                RequestLineId = request.Lines.Single().RequestLineId,
                LotId = 1,
                SourceBinId = 1,
                DestinationBinId = 2,
                Quantity = request.Lines.Single().Quantity
            }
        ]
    };

    private static void AddBin(CommercialWmsDbContext context, int binId, int warehouseId)
    {
        var zoneId = 100 + binId;
        var aisleId = 200 + binId;
        var rackId = 300 + binId;
        var shelfId = 400 + binId;
        context.WarehouseZones.Add(new WarehouseZone
        {
            ZoneId = zoneId,
            WarehouseId = warehouseId,
            ZoneCode = $"Z-{binId}",
            ZoneName = $"Zone {binId}"
        });
        context.WarehouseAisles.Add(new WarehouseAisle
        {
            AisleId = aisleId,
            ZoneId = zoneId,
            AisleCode = $"A-{binId}"
        });
        context.WarehouseRacks.Add(new WarehouseRack
        {
            RackId = rackId,
            AisleId = aisleId,
            RackCode = $"R-{binId}"
        });
        context.WarehouseShelves.Add(new WarehouseShelf
        {
            ShelfId = shelfId,
            RackId = rackId,
            ShelfCode = $"S-{binId}"
        });
        context.WarehouseBins.Add(new WarehouseBin
        {
            BinId = binId,
            ShelfId = shelfId,
            BinCode = $"B-{binId}",
            IsActive = true
        });
    }

    private static ClaimsPrincipal BranchManager() =>
        new(User(
            2,
            new Claim("employee_id", "20"),
            new Claim("warehouse_scope", "10:Manager")));

    private static ClaimsPrincipal Administrator() =>
        new(User(1, new Claim(ClaimTypes.Role, SystemRoles.Admin)));

    private static ClaimsPrincipal SourceManager() =>
        new(User(
            3,
            new Claim("employee_id", "21"),
            new Claim("warehouse_scope", "11:Manager")));

    private static ClaimsPrincipal CentralManager() => SourceManager();

    private static ClaimsPrincipal OtherBranchManager() =>
        new(User(
            4,
            new Claim("employee_id", "22"),
            new Claim("warehouse_scope", "12:Manager")));

    private static ClaimsPrincipal QualityControl() =>
        new(User(
            5,
            new Claim("employee_id", "23"),
            new Claim("warehouse_scope", "10:QualityControl")));

    private static ClaimsPrincipal BranchStaff() =>
        new(User(
            6,
            new Claim("employee_id", "24"),
            new Claim("warehouse_scope", "10:Staff")));

    private static void AddCentralManager(CommercialWmsDbContext context)
    {
        context.Warehouses.Add(Warehouse(11, WarehouseTypes.Central));
        context.Employees.Add(Employee(21));
        context.WarehouseEmployees.Add(new WarehouseEmployee
        {
            WarehouseId = 11,
            EmployeeId = 21,
            AssignmentRole = WarehouseAssignmentRoles.Manager,
            AssignedFrom = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))
        });
    }

    private static ClaimsIdentity User(int userId, params Claim[] claims) =>
        new(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), .. claims],
            "test");

    private static Warehouse Warehouse(int id, string type) => new()
    {
        WarehouseId = id,
        WarehouseCode = $"WH-{id:000}",
        WarehouseName = $"Warehouse {id}",
        Address = "Address",
        WarehouseType = type
    };

    private static Employee Employee(int id) => new()
    {
        EmployeeId = id,
        EmployeeCode = $"EMP-{id:000}",
        FullName = $"Employee {id}"
    };
}
