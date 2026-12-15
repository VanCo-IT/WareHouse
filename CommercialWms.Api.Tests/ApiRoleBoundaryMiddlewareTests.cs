using System.Security.Claims;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Middleware;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class ApiRoleBoundaryMiddlewareTests
{
    [Theory]
    [InlineData("/api/admin/users", "GET", StatusCodes.Status204NoContent)]
    [InlineData("/api/Warehouses", "GET", StatusCodes.Status204NoContent)]
    [InlineData("/api/warehouses/1", "GET", StatusCodes.Status403Forbidden)]
    [InlineData("/api/warehouses", "POST", StatusCodes.Status403Forbidden)]
    [InlineData("/api/receiving/receipts", "GET", StatusCodes.Status403Forbidden)]
    public async Task SystemAdmin_IsRestrictedToApplicationAdministration(
        string path,
        string method,
        int expectedStatusCode)
    {
        var context = CreateContext(path, method, SystemRoles.SystemAdmin);
        var nextCalled = false;
        var middleware = new ApiRoleBoundaryMiddleware(_ =>
        {
            nextCalled = true;
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.Equal(expectedStatusCode, context.Response.StatusCode);
        Assert.Equal(expectedStatusCode != StatusCodes.Status403Forbidden, nextCalled);
    }

    [Theory]
    [InlineData("/api/products", StatusCodes.Status204NoContent)]
    [InlineData("/api/receiving/receipts", StatusCodes.Status204NoContent)]
    [InlineData("/api/outbound/orders", StatusCodes.Status204NoContent)]
    [InlineData("/api/admin/users", StatusCodes.Status403Forbidden)]
    [InlineData("/api/inventory", StatusCodes.Status403Forbidden)]
    public async Task VanCoTester_IsRestrictedToProductsReceivingAndOutbound(
        string path,
        int expectedStatusCode)
    {
        var context = CreateContext(path, "GET", SystemRoles.VanCoTester);
        var nextCalled = false;
        var middleware = new ApiRoleBoundaryMiddleware(_ =>
        {
            nextCalled = true;
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(context);

        Assert.Equal(expectedStatusCode, context.Response.StatusCode);
        Assert.Equal(expectedStatusCode != StatusCodes.Status403Forbidden, nextCalled);
    }

    private static DefaultHttpContext CreateContext(string path, string method, string role)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Method = method;
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Role, role)],
            "test"));
        return context;
    }
}
