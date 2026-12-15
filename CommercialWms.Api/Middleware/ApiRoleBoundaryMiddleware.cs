using System.Security.Claims;
using CommercialWms.Api.Entities;

namespace CommercialWms.Api.Middleware;

public sealed class ApiRoleBoundaryMiddleware(RequestDelegate next)
{
    private static readonly string[] TesterApiPrefixes =
    [
        "/api/products",
        "/api/receiving",
        "/api/outbound"
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            var user = context.User;
            var path = context.Request.Path;
            if (user.IsInRole(SystemRoles.SystemAdmin)
                && !IsPath(path, "/api/admin")
                && !(path.Equals("/api/warehouses", StringComparison.OrdinalIgnoreCase)
                    && HttpMethods.IsGet(context.Request.Method))
                && !IsPath(path, "/api/auth/me"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            if (user.IsInRole(SystemRoles.VanCoTester)
                && !TesterApiPrefixes.Any(prefix => IsPath(path, prefix))
                && !IsPath(path, "/api/auth/me"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }

        await next(context);
    }

    private static bool IsPath(PathString path, string prefix) =>
        path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase);
}
