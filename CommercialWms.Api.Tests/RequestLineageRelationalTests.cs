using System.Data.Common;
using System.Security.Claims;
using CommercialWms.Api.Contracts.Requests;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class RequestLineageRelationalTests
{
    [Fact]
    public async Task RelationalConstraints_AllowLegacyRowsAndRejectCrossRequestLineage()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(new SqliteIdentityTypeInterceptor())
            .Options;

        await using var context = new CommercialWmsDbContext(options);
        await context.Database.EnsureCreatedAsync();
        await SeedRelationalDataAsync(context);

        var legacyTransfer = new StockTransfer
        {
            TransferId = 1,
            TransferNumber = "LEGACY-1",
            LineageKind = StockTransferLineageKinds.Legacy,
            WmsRequestIdKey = 0,
            SourceWarehouseId = 1,
            DestinationWarehouseId = 2,
            RequestedAt = DateTime.UtcNow,
            Status = "Draft"
        };
        context.StockTransfers.Add(legacyTransfer);
        await context.SaveChangesAsync();
        context.StockTransferDetails.Add(new StockTransferDetail
        {
            TransferDetailId = 1,
            TransferId = 1,
            LineageKind = StockTransferLineageKinds.Legacy,
            WmsRequestIdKey = 0,
            ProductId = 6,
            LotId = 1,
            SourceBinId = 1,
            DestinationBinId = 2,
            RequestedQuantity = 4,
            ReceivedQuantity = 0
        });
        await context.SaveChangesAsync();

        var loadedLegacyTransfer = await context.StockTransfers.SingleAsync();
        var loadedLegacyDetail = await context.StockTransferDetails.SingleAsync();
        Assert.Null(loadedLegacyTransfer.WmsRequestId);
        Assert.Null(loadedLegacyDetail.WmsRequestId);
        Assert.Null(loadedLegacyDetail.WmsRequestLineId);

        context.StockTransfers.AddRange(
            RequestTransfer(2, 1, "REQ-TRANSFER-1"),
            RequestTransfer(3, 2, "REQ-TRANSFER-2"));
        await context.SaveChangesAsync();

        context.StockTransferDetails.Add(new StockTransferDetail
        {
            TransferDetailId = 2,
            TransferId = 2,
            WmsRequestId = 2,
            WmsRequestIdKey = 2,
            WmsRequestLineId = 2,
            UnitId = 5,
            LineageKind = StockTransferLineageKinds.Request,
            ProductId = 6,
            LotId = 1,
            SourceBinId = 1,
            DestinationBinId = 2,
            RequestedQuantity = 1,
            ReceivedQuantity = 0
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task RelationalConstraints_AllowSplitDetailsAndPreserveLineageConstraints()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(new SqliteIdentityTypeInterceptor())
            .Options;

        await using (var context = new CommercialWmsDbContext(options))
        {
            await context.Database.EnsureCreatedAsync();
            await SeedRelationalDataAsync(context);
            context.StockTransfers.AddRange(
                RequestTransfer(4, 1, "REQ-TRANSFER-SPLIT"),
                new StockTransfer
                {
                    TransferId = 5,
                    TransferNumber = "LEGACY-SPLIT",
                    LineageKind = StockTransferLineageKinds.Legacy,
                    WmsRequestIdKey = 0,
                    SourceWarehouseId = 1,
                    DestinationWarehouseId = 2,
                    RequestedAt = DateTime.UtcNow,
                    Status = "Draft"
                });
            await context.SaveChangesAsync();

            context.StockTransferDetails.AddRange(
                RequestTransferDetail(20, 4, 1, 1, 2),
                RequestTransferDetail(21, 4, 1, 1, 2),
                new StockTransferDetail
                {
                    TransferDetailId = 22,
                    TransferId = 5,
                    LineageKind = StockTransferLineageKinds.Legacy,
                    WmsRequestIdKey = 0,
                    ProductId = 6,
                    LotId = 1,
                    SourceBinId = 1,
                    DestinationBinId = 2,
                    RequestedQuantity = 4,
                    ReceivedQuantity = 0
                });
            await context.SaveChangesAsync();

            var splitDetails = await context.StockTransferDetails
                .Where(item => item.TransferId == 4 && item.WmsRequestLineId == 1)
                .ToListAsync();
            Assert.Equal(2, splitDetails.Count);
            Assert.All(splitDetails, item => Assert.Equal(1, item.WmsRequestId));

            var legacyDetail = await context.StockTransferDetails
                .SingleAsync(item => item.TransferId == 5);
            Assert.Null(legacyDetail.WmsRequestLineId);
            Assert.Null(legacyDetail.UnitId);

            var index = context.Model.FindEntityType(typeof(StockTransferDetail))!
                .GetIndexes()
                .Single(item => item.Properties.Select(property => property.Name)
                    .SequenceEqual(new[] { "TransferId", "WmsRequestLineId" }));
            Assert.Equal("IX_StockTransferDetails_TransferId_WmsRequestLineId", index.GetDatabaseName());
            Assert.False(index.IsUnique);
            Assert.Equal("[WmsRequestLineId] IS NOT NULL", index.GetFilter());
        }

        await using (var context = new CommercialWmsDbContext(options))
        {
            context.StockTransferDetails.Add(new StockTransferDetail
            {
                TransferDetailId = 23,
                TransferId = 5,
                LineageKind = StockTransferLineageKinds.Legacy,
                WmsRequestIdKey = 0,
                WmsRequestLineId = 1,
                UnitId = 5,
                ProductId = 6,
                LotId = 1,
                SourceBinId = 1,
                DestinationBinId = 2,
                RequestedQuantity = 1,
                ReceivedQuantity = 0
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }

        await using (var context = new CommercialWmsDbContext(options))
        {
            context.StockTransferDetails.Add(RequestTransferDetail(24, 4, 1, 2, 1));
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task RelationalConstraints_RejectRequestLineWithMismatchedParentRequest()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(new SqliteIdentityTypeInterceptor())
            .Options;
        await using var context = new CommercialWmsDbContext(options);
        await context.Database.EnsureCreatedAsync();
        await SeedRelationalDataAsync(context);

        context.WmsRequestLines.Add(new WmsRequestLine
        {
            RequestLineId = 3,
            RequestId = 2,
            OriginalRequestId = 1,
            OriginalRequestIdKey = 1,
            OriginalRequestLineId = 2,
            LineageKind = WmsRequestLineageKinds.Request,
            ProductId = 6,
            UnitId = 5,
            Quantity = 1
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task RelationalConstraints_RejectRequestTransferWithoutLineage()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(new SqliteIdentityTypeInterceptor())
            .Options;
        await using var context = new CommercialWmsDbContext(options);
        await context.Database.EnsureCreatedAsync();
        await SeedRelationalDataAsync(context);

        context.StockTransfers.Add(new StockTransfer
        {
            TransferId = 4,
            TransferNumber = "INVALID-NO-LINEAGE",
            LineageKind = StockTransferLineageKinds.Request,
            WmsRequestIdKey = 0,
            SourceWarehouseId = 1,
            DestinationWarehouseId = 2,
            RequestedAt = DateTime.UtcNow,
            Status = "Draft"
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task StockTransferCreation_RollsBackTransferWhenDetailSaveFails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        connection.CreateFunction("sysutcdatetime", () => DateTime.UtcNow);
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(new SqliteIdentityTypeInterceptor(), new FailDetailSaveInterceptor())
            .Options;
        await using (var context = new CommercialWmsDbContext(options))
        {
            await context.Database.EnsureCreatedAsync();
            await SeedRelationalDataAsync(context);
            var source = await context.Warehouses.SingleAsync(item => item.WarehouseId == 1);
            source.WarehouseType = WarehouseTypes.Branch;
            source.ParentWarehouseId = 2;
            var destination = await context.Warehouses.SingleAsync(item => item.WarehouseId == 2);
            destination.WarehouseType = WarehouseTypes.Central;

            context.WmsRequests.Add(new WmsRequest
            {
                RequestId = 3,
                RequestNumber = "REQ-3",
                RequestType = WmsRequestTypes.Transfer,
                Status = WmsRequestStatuses.Approved,
                RequesterUserId = 1,
                SourceWarehouseId = 1,
                DestinationWarehouseId = 2,
                SourceAssignmentVersion = 0,
                ApprovedByUserId = 1,
                ApprovedAt = DateTime.UtcNow,
                OriginalRequestIdKey = 0,
                Reason = "Transfer test",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
            context.WmsRequestLines.Add(new WmsRequestLine
            {
                RequestLineId = 3,
                RequestId = 3,
                OriginalRequestIdKey = 0,
                LineageKind = WmsRequestLineageKinds.Root,
                ProductId = 6,
                UnitId = 5,
                Quantity = 2
            });
            context.WmsRequestHistory.Add(new WmsRequestHistory
            {
                RequestHistoryId = 1,
                RequestId = 3,
                UserId = 1,
                ActionName = "SourceAccepted",
                FromStatus = WmsRequestStatuses.Approved,
                ToStatus = WmsRequestStatuses.Approved,
                WarehouseId = 1,
                SourceAssignmentVersion = 0,
                CreatedAt = DateTime.UtcNow
            });
            context.InventoryBalances.Add(new InventoryBalance
            {
                LotId = 1,
                BinId = 1,
                QuantityOnHand = 2,
                QuantityReserved = 0,
                UpdatedAt = DateTime.UtcNow
            });
            await context.SaveChangesAsync();

            var service = new RequestsService(context);
            var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, "1"),
                new Claim(ClaimTypes.Role, SystemRoles.Admin)
            ], "test"));
            await Assert.ThrowsAsync<DbUpdateException>(() => service.CreateStockTransferAsync(
                principal,
                3,
                new StockTransferCreateRequest
                {
                    Details =
                    [
                        new StockTransferDetailCreateRequest
                        {
                            RequestLineId = 3,
                            LotId = 1,
                            SourceBinId = 1,
                            DestinationBinId = 2,
                            Quantity = 2
                        }
                    ]
                },
                CancellationToken.None));
        }

        var verifyOptions = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(new SqliteIdentityTypeInterceptor())
            .Options;
        await using var verifyContext = new CommercialWmsDbContext(verifyOptions);
        Assert.Empty(await verifyContext.StockTransfers.Where(item => item.WmsRequestId == 3).ToListAsync());
    }

    private static async Task SeedRelationalDataAsync(CommercialWmsDbContext context)
    {
        context.ApplicationUsers.Add(new ApplicationUser
        {
            Id = 1,
            UserName = "lineage-test",
            NormalizedUserName = "LINEAGE-TEST",
            IsActive = true
        });
        context.Warehouses.AddRange(
            Warehouse(1),
            Warehouse(2));
        context.ProductCategories.Add(new ProductCategory
        {
            CategoryId = 1,
            CategoryCode = "CAT-1",
            CategoryName = "Category 1",
            IsActive = true
        });
        context.Products.Add(new Product
        {
            ProductId = 6,
            SKU = "SKU-6",
            ProductName = "Product 6",
            CategoryId = 1,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
        context.Units.Add(new Unit
        {
            UnitId = 5,
            UnitCode = "UN-5",
            UnitName = "Each",
            IsActive = true
        });
        context.Countries.Add(new Country
        {
            CountryId = 99,
            CountryCode = "TST",
            CountryName = "Test Country"
        });
        context.Manufacturers.Add(new Manufacturer
        {
            ManufacturerId = 1,
            ManufacturerCode = "MFG-1",
            ManufacturerName = "Manufacturer 1",
            CountryId = 99
        });
        context.InventoryLots.Add(new InventoryLot
        {
            LotId = 1,
            LotCode = "LOT-1",
            ProductId = 6,
            ManufacturerId = 1,
            CountryId = 99,
            CreatedAt = DateTime.UtcNow
        });

        AddBinLocation(context, 1, 1);
        AddBinLocation(context, 2, 2);
        var firstRequest = Request(1, null, 0);
        var secondRequest = Request(2, 1, 1);
        context.WmsRequests.AddRange(firstRequest, secondRequest);
        context.WmsRequestLines.AddRange(
            new WmsRequestLine
            {
                RequestLineId = 1,
                RequestId = 1,
                OriginalRequestIdKey = 0,
                ProductId = 6,
                UnitId = 5,
                Quantity = 4
            },
            new WmsRequestLine
            {
                RequestLineId = 2,
                RequestId = 2,
                OriginalRequestIdKey = 1,
                LineageKind = WmsRequestLineageKinds.Legacy,
                ProductId = 6,
                UnitId = 5,
                Quantity = 4
            });
        await context.SaveChangesAsync();
    }

    private static WmsRequest Request(long id, long? originalRequestId, long originalRequestIdKey) => new()
    {
        RequestId = id,
        RequestNumber = $"REQ-{id}",
        RequestType = WmsRequestTypes.Transfer,
        Status = WmsRequestStatuses.Draft,
        RequesterUserId = 1,
        OriginalRequestId = originalRequestId,
        OriginalRequestIdKey = originalRequestIdKey,
        Reason = "Relational test",
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    private static StockTransfer RequestTransfer(long transferId, long requestId, string number) => new()
    {
        TransferId = transferId,
        TransferNumber = number,
        WmsRequestId = requestId,
        WmsRequestIdKey = requestId,
        LineageKind = StockTransferLineageKinds.Request,
        SourceWarehouseId = 1,
        DestinationWarehouseId = 2,
        RequestedAt = DateTime.UtcNow,
        Status = "Draft"
    };

    private static StockTransferDetail RequestTransferDetail(
        long detailId,
        long transferId,
        long requestId,
        long requestLineId,
        decimal quantity) => new()
    {
        TransferDetailId = detailId,
        TransferId = transferId,
        WmsRequestId = requestId,
        WmsRequestIdKey = requestId,
        WmsRequestLineId = requestLineId,
        UnitId = 5,
        LineageKind = StockTransferLineageKinds.Request,
        ProductId = 6,
        LotId = 1,
        SourceBinId = 1,
        DestinationBinId = 2,
        RequestedQuantity = quantity,
        ReceivedQuantity = 0
    };

    private static Warehouse Warehouse(int id) => new()
    {
        WarehouseId = id,
        WarehouseCode = $"WH-{id}",
        WarehouseName = $"Warehouse {id}",
        Address = "Test",
        WarehouseType = WarehouseTypes.Unclassified
    };

    private static void AddBinLocation(CommercialWmsDbContext context, int id, int warehouseId)
    {
        var zoneId = 100 + id;
        var aisleId = 200 + id;
        var rackId = 300 + id;
        var shelfId = 400 + id;
        context.WarehouseZones.Add(new WarehouseZone
        {
            ZoneId = zoneId,
            WarehouseId = warehouseId,
            ZoneCode = $"Z-{id}",
            ZoneName = $"Zone {id}"
        });
        context.WarehouseAisles.Add(new WarehouseAisle
        {
            AisleId = aisleId,
            ZoneId = zoneId,
            AisleCode = $"A-{id}"
        });
        context.WarehouseRacks.Add(new WarehouseRack
        {
            RackId = rackId,
            AisleId = aisleId,
            RackCode = $"R-{id}"
        });
        context.WarehouseShelves.Add(new WarehouseShelf
        {
            ShelfId = shelfId,
            RackId = rackId,
            ShelfCode = $"S-{id}"
        });
        context.WarehouseBins.Add(new WarehouseBin
        {
            BinId = id,
            ShelfId = shelfId,
            BinCode = $"B-{id}",
            IsActive = true
        });
    }

    private sealed class SqliteIdentityTypeInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            command.CommandText = command.CommandText
                .Replace(" bigint NOT NULL", " INTEGER NOT NULL", StringComparison.OrdinalIgnoreCase)
                .Replace(" int NOT NULL", " INTEGER NOT NULL", StringComparison.OrdinalIgnoreCase)
                .Replace(" bigint NULL", " INTEGER NULL", StringComparison.OrdinalIgnoreCase)
                .Replace(" int NULL", " INTEGER NULL", StringComparison.OrdinalIgnoreCase)
                .Replace("nvarchar(max)", "TEXT", StringComparison.OrdinalIgnoreCase)
                .Replace("varchar(max)", "TEXT", StringComparison.OrdinalIgnoreCase);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class FailDetailSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.ChangeTracker.Entries<StockTransferDetail>()
                .Any(entry => entry.State == EntityState.Added) == true)
            {
                return ValueTask.FromException<InterceptionResult<int>>(
                    new DbUpdateException("Injected detail failure."));
            }

            return ValueTask.FromResult(result);
        }
    }
}
