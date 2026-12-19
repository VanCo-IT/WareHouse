using CommercialWms.Api.Contracts.Auth;
using CommercialWms.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CommercialWms.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/auth/demo-accounts")]
public sealed class DemoLoginController(
    DemoLoginService demoLoginService,
    IWebHostEnvironment environment) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<DemoLoginAccountResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<IReadOnlyList<DemoLoginAccountResponse>> GetAccounts()
    {
        if (!environment.IsDevelopment() || !demoLoginService.IsEnabled)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        return Ok(demoLoginService.GetConfiguredAccounts());
    }

    [HttpGet("central-warehouse")]
    [ProducesResponseType(typeof(IReadOnlyList<DemoLoginAccountResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<IReadOnlyList<DemoLoginAccountResponse>> GetCentralWarehouseAccounts()
    {
        if (!environment.IsDevelopment() || !demoLoginService.IsCentralWarehouseQuickLoginEnabled)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-store";
        return Ok(demoLoginService.GetCentralWarehouseQuickAccounts());
    }
}
