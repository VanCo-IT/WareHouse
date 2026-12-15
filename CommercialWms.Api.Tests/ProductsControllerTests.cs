using CommercialWms.Api.Contracts.Products;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class ProductsControllerTests
{
    [Fact]
    public async Task CreateProduct_StoresBaseAndDirectPackageConversions()
    {
        await using var context = CreateContext();
        SeedReferences(context);

        var result = await new ProductsController(context).CreateProduct(
            CreateRequest(
                [
                    Mapping(1, 1, true),
                    Mapping(2, 10, false),
                    Mapping(3, 100, false)
                ]),
            CancellationToken.None);

        Assert.IsType<CreatedAtActionResult>(result.Result);
        var storedUnits = await context.ProductUnits.OrderBy(link => link.UnitId).ToListAsync();
        Assert.Collection(storedUnits,
            unit => Assert.Equal((1, 1m, true), (unit.UnitId, unit.ConversionToBase, unit.IsBaseUnit)),
            unit => Assert.Equal((2, 10m, false), (unit.UnitId, unit.ConversionToBase, unit.IsBaseUnit)),
            unit => Assert.Equal((3, 100m, false), (unit.UnitId, unit.ConversionToBase, unit.IsBaseUnit)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public async Task CreateProduct_RejectsNonPositiveConversion(decimal conversion)
    {
        await using var context = CreateContext();
        SeedReferences(context);

        var result = await new ProductsController(context).CreateProduct(
            CreateRequest([Mapping(1, 1, true), Mapping(2, conversion, false)]),
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Empty(await context.Products.ToListAsync());
        Assert.Empty(await context.ProductUnits.ToListAsync());
    }

    [Fact]
    public async Task UpdateProduct_RejectsRemovingOrChangingAUnitUsedByHistory()
    {
        await using var context = CreateContext();
        SeedProductWithUnits(context);
        context.PurchaseOrderDetails.Add(new PurchaseOrderDetail
        {
            PurchaseOrderDetailId = 1,
            PurchaseOrderId = 1,
            ProductId = 1,
            UnitId = 2,
            OrderedQuantity = 3,
            UnitPrice = 1
        });
        await context.SaveChangesAsync();

        var request = UpdateRequest(
            baseUnitId: 1,
            Mapping(1, 1, true),
            Mapping(3, 100, false));
        var result = await new ProductsController(context).UpdateProduct(1, request, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
        Assert.Contains(await context.ProductUnits.ToListAsync(), link => link.UnitId == 2 && link.ConversionToBase == 10);
    }

    [Fact]
    public async Task UpdateProduct_RejectsChangingConversionUsedByHistoricalLines()
    {
        await using var context = CreateContext();
        SeedProductWithUnits(context);
        context.PurchaseOrderDetails.Add(new PurchaseOrderDetail
        {
            PurchaseOrderDetailId = 1,
            PurchaseOrderId = 1,
            ProductId = 1,
            UnitId = 2,
            OrderedQuantity = 3,
            UnitPrice = 1
        });
        await context.SaveChangesAsync();

        var result = await new ProductsController(context).UpdateProduct(
            1,
            UpdateRequest(1, Mapping(1, 1, true), Mapping(2, 20, false)),
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
        Assert.Equal(10m, (await context.ProductUnits.SingleAsync(unit => unit.UnitId == 2)).ConversionToBase);
    }

    [Fact]
    public async Task UpdateProduct_RejectsChangingBaseUnitAfterProductHistoryExists()
    {
        await using var context = CreateContext();
        SeedProductWithUnits(context);
        context.PurchaseOrderDetails.Add(new PurchaseOrderDetail
        {
            PurchaseOrderDetailId = 1,
            PurchaseOrderId = 1,
            ProductId = 1,
            UnitId = 2,
            OrderedQuantity = 3,
            UnitPrice = 1
        });
        await context.SaveChangesAsync();

        var result = await new ProductsController(context).UpdateProduct(
            1,
            UpdateRequest(baseUnitId: 2, Mapping(2, 1, true)),
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
        Assert.Contains(await context.ProductUnits.ToListAsync(), link => link.UnitId == 1 && link.IsBaseUnit);
    }

    [Fact]
    public async Task UpdateProduct_RequiresExplicitBaseWhenLegacyMappingIsAmbiguous()
    {
        await using var context = CreateContext();
        SeedProductWithUnits(context);
        foreach (var link in await context.ProductUnits.ToListAsync())
        {
            link.IsBaseUnit = false;
        }
        await context.SaveChangesAsync();

        var result = await new ProductsController(context).UpdateProduct(
            1,
            UpdateRequest(1, Mapping(1, 1, true), Mapping(2, 10, false)),
            CancellationToken.None);

        Assert.IsType<OkObjectResult>(result.Result);
        Assert.Single(await context.ProductUnits.Where(unit => unit.IsBaseUnit).ToListAsync());
    }

    [Fact]
    public async Task GetProductUnits_ReportsUseAndBaseChangeSafety()
    {
        await using var context = CreateContext();
        SeedProductWithUnits(context);
        context.SalesOrderDetails.Add(new SalesOrderDetail
        {
            SalesOrderDetailId = 1,
            SalesOrderId = 1,
            ProductId = 1,
            UnitId = 2,
            Quantity = 2,
            UnitPrice = 1
        });
        await context.SaveChangesAsync();

        var result = await new ProductsController(context).GetProductUnits(1, CancellationToken.None);

        var response = Assert.IsType<ProductUnitsResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.False(response.CanChangeBaseUnit);
        Assert.True(response.Units.Single(unit => unit.UnitId == 2).IsInUse);
        Assert.False(response.Units.Single(unit => unit.UnitId == 1).IsInUse);
    }

    private static ProductCreateRequest CreateRequest(IReadOnlyList<ProductUnitInputRequest> units)
    {
        return new ProductCreateRequest
        {
            SKU = "UNIT-TEST",
            ProductName = "Unit Test Product",
            CategoryId = 1,
            UnitId = 1,
            Units = units
        };
    }

    private static ProductUpdateRequest UpdateRequest(
        int baseUnitId,
        params ProductUnitInputRequest[] units)
    {
        return new ProductUpdateRequest
        {
            SKU = "UNIT-TEST",
            ProductName = "Unit Test Product",
            CategoryId = 1,
            UnitId = baseUnitId,
            Units = units,
            IsPerishable = false,
            IsActive = true
        };
    }

    private static ProductUnitInputRequest Mapping(int unitId, decimal conversion, bool isBase)
    {
        return new ProductUnitInputRequest
        {
            UnitId = unitId,
            ConversionToBase = conversion,
            IsBaseUnit = isBase
        };
    }

    private static CommercialWmsDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseInMemoryDatabase($"ProductUnits-{Guid.NewGuid():N}")
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new CommercialWmsDbContext(options);
    }

    private static void SeedReferences(CommercialWmsDbContext context)
    {
        context.ProductCategories.Add(new ProductCategory
        {
            CategoryId = 1,
            CategoryCode = "UNIT",
            CategoryName = "Unit Tests"
        });
        context.Units.AddRange(
            new Unit { UnitId = 1, UnitCode = "EA", UnitName = "Each" },
            new Unit { UnitId = 2, UnitCode = "BOX", UnitName = "Box" },
            new Unit { UnitId = 3, UnitCode = "CASE", UnitName = "Case" });
        context.SaveChanges();
    }

    private static void SeedProductWithUnits(CommercialWmsDbContext context)
    {
        SeedReferences(context);
        context.Products.Add(new Product
        {
            ProductId = 1,
            SKU = "UNIT-TEST",
            ProductName = "Unit Test Product",
            CategoryId = 1
        });
        context.ProductUnits.AddRange(
            new ProductUnit
            {
                ProductUnitId = 1,
                ProductId = 1,
                UnitId = 1,
                ConversionToBase = 1,
                IsBaseUnit = true
            },
            new ProductUnit
            {
                ProductUnitId = 2,
                ProductId = 1,
                UnitId = 2,
                ConversionToBase = 10,
                IsBaseUnit = false
            });
        context.SaveChanges();
    }
}
