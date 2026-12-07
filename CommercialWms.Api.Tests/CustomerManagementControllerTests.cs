using CommercialWms.Api.Contracts.CustomerAddresses;
using CommercialWms.Api.Contracts.Customers;
using CommercialWms.Api.Contracts.CustomerTypes;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class CustomerManagementControllerTests
{
    [Fact]
    public async Task CreateCustomer_WithDuplicateCode_ReturnsConflict()
    {
        await using var context = await CreateContextAsync();
        context.Customers.Add(new Customer
        {
            CustomerId = 1,
            CustomerCode = "CUS-001",
            CustomerName = "Existing Customer",
            CustomerTypeId = 1
        });
        await context.SaveChangesAsync();
        var controller = new CustomersController(context);

        var result = await controller.CreateCustomer(
            new CustomerCreateRequest
            {
                CustomerCode = " CUS-001 ",
                CustomerName = "Another Customer",
                CustomerTypeId = 1
            },
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result.Result);
        Assert.Single(await context.Customers.ToListAsync());
    }

    [Fact]
    public async Task CreateCustomer_WithUnknownType_ReturnsBadRequest()
    {
        await using var context = await CreateContextAsync();
        var controller = new CustomersController(context);

        var result = await controller.CreateCustomer(
            new CustomerCreateRequest
            {
                CustomerCode = "CUS-002",
                CustomerName = "Customer",
                CustomerTypeId = 99
            },
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Empty(await context.Customers.ToListAsync());
    }

    [Fact]
    public async Task DeleteCustomer_ReferencedBySalesOrder_ReturnsConflict()
    {
        await using var context = await CreateContextAsync();
        context.Customers.Add(new Customer
        {
            CustomerId = 1,
            CustomerCode = "CUS-001",
            CustomerName = "Customer",
            CustomerTypeId = 1
        });
        context.SalesOrders.Add(new SalesOrder
        {
            SalesOrderId = 5,
            SalesOrderNumber = "SO-0005",
            CustomerId = 1,
            CurrencyId = 1,
            ExchangeRate = 1,
            Status = "Draft"
        });
        await context.SaveChangesAsync();
        var controller = new CustomersController(context);

        var result = await controller.DeleteCustomer(1, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        Assert.Single(await context.Customers.ToListAsync());
    }

    [Fact]
    public async Task DeleteCustomerType_ReferencedByCustomer_ReturnsConflict()
    {
        await using var context = await CreateContextAsync();
        context.Customers.Add(new Customer
        {
            CustomerId = 1,
            CustomerCode = "CUS-001",
            CustomerName = "Customer",
            CustomerTypeId = 1
        });
        await context.SaveChangesAsync();
        var controller = new CustomerTypesController(context);

        var result = await controller.DeleteCustomerType(1, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        Assert.Single(await context.CustomerTypes.ToListAsync());
    }

    [Fact]
    public async Task SettingAddressDefault_ClearsPreviousDefault()
    {
        await using var context = await CreateContextAsync();
        AddCustomer(context, 1, "CUS-001");
        await context.SaveChangesAsync();
        var controller = new CustomerAddressesController(context);

        await controller.CreateAddress(
            1,
            new CustomerAddressCreateRequest { AddressLine = "First address" },
            CancellationToken.None);
        await controller.CreateAddress(
            1,
            new CustomerAddressCreateRequest { AddressLine = "Second address", IsDefault = true },
            CancellationToken.None);

        var addresses = await context.CustomerAddresses.OrderBy(item => item.AddressId).ToListAsync();
        Assert.Equal(2, addresses.Count);
        Assert.False(addresses[0].IsDefault);
        Assert.True(addresses[1].IsDefault);
    }

    [Fact]
    public async Task DeleteAddress_ReferencedByDelivery_ReturnsConflict()
    {
        await using var context = await CreateContextAsync();
        AddCustomer(context, 1, "CUS-001");
        context.CustomerAddresses.Add(new CustomerAddress
        {
            AddressId = 10,
            CustomerId = 1,
            AddressLine = "Delivery address",
            IsDefault = true
        });
        context.Deliveries.Add(new Delivery
        {
            DeliveryId = 20,
            DeliveryNumber = "DLV-0020",
            SalesOrderId = 30,
            WarehouseId = 1,
            DeliveryAddressId = 10,
            Status = "Draft"
        });
        await context.SaveChangesAsync();
        var controller = new CustomerAddressesController(context);

        var result = await controller.DeleteAddress(1, 10, CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
        Assert.Single(await context.CustomerAddresses.ToListAsync());
    }

    [Fact]
    public async Task UpdateAddress_FromAnotherCustomer_ReturnsNotFound()
    {
        await using var context = await CreateContextAsync();
        AddCustomer(context, 1, "CUS-001");
        AddCustomer(context, 2, "CUS-002");
        context.CustomerAddresses.Add(new CustomerAddress
        {
            AddressId = 10,
            CustomerId = 1,
            AddressLine = "Customer one's address"
        });
        await context.SaveChangesAsync();
        var controller = new CustomerAddressesController(context);

        var result = await controller.UpdateAddress(
            2,
            10,
            new CustomerAddressUpdateRequest { AddressLine = "Changed" },
            CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
        Assert.Equal("Customer one's address", (await context.CustomerAddresses.SingleAsync()).AddressLine);
    }

    [Fact]
    public async Task GetAddress_FromAnotherCustomer_ReturnsNotFound()
    {
        await using var context = await CreateContextAsync();
        AddCustomer(context, 1, "CUS-001");
        AddCustomer(context, 2, "CUS-002");
        context.CustomerAddresses.Add(new CustomerAddress
        {
            AddressId = 10,
            CustomerId = 1,
            AddressLine = "Customer one's address"
        });
        await context.SaveChangesAsync();
        var controller = new CustomerAddressesController(context);

        var result = await controller.GetAddress(2, 10, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    private static async Task<CommercialWmsDbContext> CreateContextAsync()
    {
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseInMemoryDatabase($"CustomerTests-{Guid.NewGuid():N}")
            .Options;
        var context = new CommercialWmsDbContext(options);
        context.CustomerTypes.Add(new CustomerType
        {
            CustomerTypeId = 1,
            TypeCode = "RETAIL",
            TypeName = "Retail"
        });
        await context.SaveChangesAsync();
        return context;
    }

    private static void AddCustomer(CommercialWmsDbContext context, int id, string code)
    {
        context.Customers.Add(new Customer
        {
            CustomerId = id,
            CustomerCode = code,
            CustomerName = "Customer " + id,
            CustomerTypeId = 1
        });
    }
}
