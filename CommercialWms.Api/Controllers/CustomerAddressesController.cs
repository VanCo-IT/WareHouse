using CommercialWms.Api.Contracts.CustomerAddresses;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Route("api/customers/{customerId:int}/addresses")]
public sealed class CustomerAddressesController(CommercialWmsDbContext dbContext) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CustomerAddressResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<CustomerAddressResponse>>> GetAddresses(
        int customerId,
        CancellationToken cancellationToken)
    {
        if (!await CustomerExistsAsync(customerId, cancellationToken))
        {
            return NotFound();
        }

        var addresses = await dbContext.CustomerAddresses.AsNoTracking()
            .Where(item => item.CustomerId == customerId)
            .OrderByDescending(item => item.IsDefault)
            .ThenBy(item => item.AddressId)
            .Select(item => ToResponse(item))
            .ToListAsync(cancellationToken);

        return Ok(addresses);
    }

    [HttpGet("{addressId:int}")]
    [ProducesResponseType(typeof(CustomerAddressResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerAddressResponse>> GetAddress(
        int customerId,
        int addressId,
        CancellationToken cancellationToken)
    {
        var address = await dbContext.CustomerAddresses.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.CustomerId == customerId && item.AddressId == addressId,
                cancellationToken);

        return address is null ? NotFound() : Ok(ToResponse(address));
    }

    [HttpPost]
    [ProducesResponseType(typeof(CustomerAddressResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerAddressResponse>> CreateAddress(
        int customerId,
        CustomerAddressCreateRequest request,
        CancellationToken cancellationToken)
    {
        if (!await CustomerExistsAsync(customerId, cancellationToken))
        {
            return NotFound();
        }

        var addressLine = request.AddressLine.Trim();
        if (addressLine.Length == 0)
        {
            return CatalogControllerHelpers.InvalidReference("Address line is required.");
        }

        var hasAddresses = await dbContext.CustomerAddresses
            .AnyAsync(item => item.CustomerId == customerId, cancellationToken);
        var address = new CustomerAddress
        {
            CustomerId = customerId,
            AddressLine = addressLine,
            Province = NormalizeOptional(request.Province),
            District = NormalizeOptional(request.District),
            IsDefault = request.IsDefault || !hasAddresses
        };

        if (address.IsDefault)
        {
            await ClearDefaultAddressAsync(customerId, null, cancellationToken);
        }

        dbContext.CustomerAddresses.Add(address);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (CatalogControllerHelpers.IsForeignKeyViolation(exception))
        {
            return NotFound();
        }

        return CreatedAtAction(nameof(GetAddresses), new { customerId }, ToResponse(address));
    }

    [HttpPut("{addressId:int}")]
    [ProducesResponseType(typeof(CustomerAddressResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerAddressResponse>> UpdateAddress(
        int customerId,
        int addressId,
        CustomerAddressUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var address = await dbContext.CustomerAddresses.SingleOrDefaultAsync(
            item => item.CustomerId == customerId && item.AddressId == addressId,
            cancellationToken);
        if (address is null)
        {
            return NotFound();
        }

        var addressLine = request.AddressLine.Trim();
        if (addressLine.Length == 0)
        {
            return CatalogControllerHelpers.InvalidReference("Address line is required.");
        }

        if (request.IsDefault)
        {
            await ClearDefaultAddressAsync(customerId, addressId, cancellationToken);
        }

        address.AddressLine = addressLine;
        address.Province = NormalizeOptional(request.Province);
        address.District = NormalizeOptional(request.District);
        address.IsDefault = request.IsDefault;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ToResponse(address));
    }

    [HttpDelete("{addressId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAddress(
        int customerId,
        int addressId,
        CancellationToken cancellationToken)
    {
        var address = await dbContext.CustomerAddresses.SingleOrDefaultAsync(
            item => item.CustomerId == customerId && item.AddressId == addressId,
            cancellationToken);
        if (address is null)
        {
            return NotFound();
        }

        if (await dbContext.Deliveries.AnyAsync(
                item => item.DeliveryAddressId == addressId,
                cancellationToken))
        {
            return CatalogControllerHelpers.InUseConflict(
                "The address cannot be deleted because a delivery references it.");
        }

        var wasDefault = address.IsDefault;
        dbContext.CustomerAddresses.Remove(address);
        if (wasDefault)
        {
            var replacement = await dbContext.CustomerAddresses
                .Where(item => item.CustomerId == customerId && item.AddressId != addressId)
                .OrderBy(item => item.AddressId)
                .FirstOrDefaultAsync(cancellationToken);
            if (replacement is not null)
            {
                await ClearDefaultAddressAsync(customerId, replacement.AddressId, cancellationToken);
                replacement.IsDefault = true;
            }
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (CatalogControllerHelpers.IsForeignKeyViolation(exception))
        {
            return CatalogControllerHelpers.InUseConflict(
                "The address cannot be deleted because a delivery references it.");
        }

        return NoContent();
    }

    private Task<bool> CustomerExistsAsync(int customerId, CancellationToken cancellationToken)
    {
        return dbContext.Customers.AnyAsync(item => item.CustomerId == customerId, cancellationToken);
    }

    private async Task ClearDefaultAddressAsync(
        int customerId,
        int? exceptAddressId,
        CancellationToken cancellationToken)
    {
        var defaults = await dbContext.CustomerAddresses
            .Where(item => item.CustomerId == customerId
                && item.IsDefault
                && (!exceptAddressId.HasValue || item.AddressId != exceptAddressId.Value))
            .ToListAsync(cancellationToken);
        foreach (var address in defaults)
        {
            address.IsDefault = false;
        }
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static CustomerAddressResponse ToResponse(CustomerAddress address)
    {
        return new CustomerAddressResponse(
            address.AddressId,
            address.CustomerId,
            address.AddressLine,
            address.Province,
            address.District,
            address.IsDefault);
    }
}
