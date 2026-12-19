using Microsoft.AspNetCore.Mvc.Controllers;
using CommercialWms.Api.Services;
using System.Security.Claims;

namespace CommercialWms.Api.Middleware;

public sealed class FunctionalPermissionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        FunctionalPermissionAuthorizationService permissionService)
    {
        var endpoint = context.GetEndpoint();
        var descriptor = endpoint?.Metadata.GetMetadata<ControllerActionDescriptor>();
        if (endpoint is null)
        {
            await next(context);
            return;
        }

        if (descriptor is null)
        {
            if (!context.Request.Path.StartsWithSegments("/api"))
            {
                await next(context);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "This API endpoint has no functional permission mapping."
            }, context.RequestAborted);
            return;
        }

        if (IsExempt(descriptor.ControllerName))
        {
            await next(context);
            return;
        }

        if (FunctionalPermissionAuthorizationService.IsVanCoAdmin(context.User))
        {
            await next(context);
            return;
        }

        var permissionCode = await permissionService.ResolvePermissionCodeAsync(
            descriptor.ControllerName,
            descriptor.ActionName,
            context.RequestAborted)
            ?? FunctionalPermissionCatalog.ResolvePermissionCode(
                descriptor.ControllerName,
                descriptor.ActionName);
        if (permissionCode is null)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "This API action has no functional permission mapping."
            }, context.RequestAborted);
            return;
        }

        var permissions = await permissionService.GetEffectivePermissionCodesAsync(
            context.User,
            context.RequestAborted);
        if (!permissions.Contains(permissionCode))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "The account does not have permission to perform this action.",
                permissionCode
            }, context.RequestAborted);
            return;
        }

        await next(context);
    }

    private static bool IsExempt(string controllerName) =>
        controllerName is "Auth" or "DemoLogin" or "FunctionalPermissions";
}
