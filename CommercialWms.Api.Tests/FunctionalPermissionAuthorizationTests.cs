using System.Security.Claims;
using CommercialWms.Api.Controllers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using CommercialWms.Api.Middleware;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CommercialWms.Api.Tests;

public sealed class FunctionalPermissionAuthorizationTests
{
    [Fact]
    public async Task AccountAllowAndDenyOverridesTakePrecedenceOverWarehouseRoleDefaults()
    {
        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();
        context.FunctionalPermissionUserOverrides.AddRange(
            new FunctionalPermissionUserOverride
            {
                UserId = 31,
                PermissionCode = "products.view",
                IsGranted = false
            },
            new FunctionalPermissionUserOverride
            {
                UserId = 31,
                PermissionCode = "products.delete",
                IsGranted = true
            });
        await context.SaveChangesAsync();

        var principal = CreatePrincipal("31", "6:Staff");
        var effective = await new FunctionalPermissionAuthorizationService(context)
            .GetEffectivePermissionCodesAsync(principal, CancellationToken.None);

        Assert.DoesNotContain("products.view", effective);
        Assert.Contains("products.delete", effective);
        Assert.Contains("requests.create", effective);

        var inherited = await new FunctionalPermissionAuthorizationService(context)
            .GetEffectivePermissionCodesAsync(CreatePrincipal("32", "6:Staff"), CancellationToken.None);
        Assert.Contains("products.view", inherited);
    }

    [Fact]
    public async Task VanCoAdminHasProtectedEffectivePermissionsEvenWithoutRoleGrantRows()
    {
        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();
        var principal = CreatePrincipal("1", null, "VanCoAdmin", SystemRoles.SystemAdmin);

        var effective = await new FunctionalPermissionAuthorizationService(context)
            .GetEffectivePermissionCodesAsync(principal, CancellationToken.None);

        Assert.Contains("admin-users.roles", effective);
        Assert.Contains("products.delete", effective);
    }

    [Fact]
    public async Task MiddlewareDeniesDirectApiCallWithoutFunctionalPermission()
    {
        await using var context = CreateContext();
        await context.Database.EnsureCreatedAsync();
        var services = new ServiceCollection()
            .AddSingleton(context)
            .AddScoped<FunctionalPermissionAuthorizationService>()
            .BuildServiceProvider();
        var http = new DefaultHttpContext
        {
            RequestServices = services,
            User = CreatePrincipal("31", null)
        };
        http.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new ControllerActionDescriptor
            {
                ControllerName = "Products",
                ActionName = "GetProducts"
            }),
            "Products.GetProducts"));
        var nextCalled = false;
        var middleware = new FunctionalPermissionMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(http, services.GetRequiredService<FunctionalPermissionAuthorizationService>());

        Assert.Equal(StatusCodes.Status403Forbidden, http.Response.StatusCode);
        Assert.False(nextCalled);
    }

    [Fact]
    public void EveryControllerActionHasPermissionMappingOrExplicitAuthenticationExemption()
    {
        var unmapped = typeof(FunctionalPermissionsController).Assembly
            .GetTypes()
            .Where(type => type.Namespace == "CommercialWms.Api.Controllers"
                && type.Name.EndsWith("Controller", StringComparison.Ordinal))
            .Where(type => type.Name is not "AuthController"
                and not "DemoLoginController"
                and not "FunctionalPermissionsController")
            .SelectMany(type => type.GetMethods()
                .Where(method => method.DeclaringType == type
                    && method.GetCustomAttributes(typeof(HttpMethodAttribute), true).Length > 0)
                .Select(method => $"{type.Name}/{method.Name}"))
            .Where(action =>
            {
                var separator = action.IndexOf('/');
                var controller = action[..separator][..^"Controller".Length];
                var method = action[(separator + 1)..];
                return FunctionalPermissionCatalog.ResolvePermissionCode(controller, method) is null;
            })
            .ToArray();

        Assert.Empty(unmapped);
    }

    private static CommercialWmsDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<CommercialWmsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new CommercialWmsDbContext(options);
    }

    private static ClaimsPrincipal CreatePrincipal(
        string userId,
        string? warehouseScope,
        params string[] roles)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId),
            new(ClaimTypes.Name, userId == "1" ? "VanCoAdmin" : "TestUser")
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        if (warehouseScope is not null)
        {
            claims.Add(new Claim("warehouse_scope", warehouseScope));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }
}
