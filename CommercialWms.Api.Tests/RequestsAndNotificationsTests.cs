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
    public async Task BranchUser_CannotCreateTransferRequest()
    {
        await using var context = await CreateContextAsync();
        await SeedRequestContextAsync(context);
        var service = new RequestsService(context);

        var exception = await Assert.ThrowsAsync<RequestOperationException>(() =>
            service.CreateRequestAsync(
                BranchManager(),
                CreateInboundRequest() with
                {
                    RequestType = WmsRequestTypes.Transfer,
                    SourceWarehouseId = 10,
                    DestinationWarehouseId = 11
                },
                CancellationToken.None));

        Assert.Equal(StatusCodes.Status403Forbidden, exception.StatusCode);
        Assert.Empty(await context.WmsRequests.ToListAsync());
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
        var transfer = await service.CreateStockTransferAsync(
            Administrator(),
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
        Assert.Empty(await context.InventoryTransactions.ToListAsync());
        Assert.Empty(await context.InventoryBalances.ToListAsync());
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
