using CommercialWms.Api.Contracts.Common;
using CommercialWms.Api.Contracts.CustomerTypes;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Route("api/customer-types")]
public sealed class CustomerTypesController(CommercialWmsDbContext dbContext) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CustomerTypeResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CustomerTypeResponse>>> GetCustomerTypes(
        [FromQuery] CatalogListQuery query,
        CancellationToken cancellationToken)
    {
        var types = dbContext.CustomerTypes.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            types = types.Where(item => item.TypeCode.Contains(search) || item.TypeName.Contains(search));
        }

        var totalCount = await types.CountAsync(cancellationToken);
        var result = await types
            .OrderBy(item => item.TypeCode)
            .ApplyCatalogPaging(query, totalCount, Response.Headers)
            .Select(item => ToResponse(item))
            .ToListAsync(cancellationToken);

        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(CustomerTypeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerTypeResponse>> GetCustomerType(
        int id,
        CancellationToken cancellationToken)
    {
        var type = await dbContext.CustomerTypes
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.CustomerTypeId == id, cancellationToken);

        return type is null ? NotFound() : Ok(ToResponse(type));
    }

    [HttpPost]
    [ProducesResponseType(typeof(CustomerTypeResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CustomerTypeResponse>> CreateCustomerType(
        CustomerTypeCreateRequest request,
        CancellationToken cancellationToken)
    {
        var code = request.TypeCode.Trim();
        var name = request.TypeName.Trim();
        if (code.Length == 0 || name.Length == 0)
        {
            return CatalogControllerHelpers.InvalidReference("Type code and type name are required.");
        }

        if (await dbContext.CustomerTypes.AnyAsync(item => item.TypeCode == code, cancellationToken))
        {
            return TypeCodeConflict();
        }

        var type = new CustomerType { TypeCode = code, TypeName = name };
        dbContext.CustomerTypes.Add(type);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            CatalogControllerHelpers.IsUniqueViolation(exception, "IX_CustomerTypes_TypeCode"))
        {
            return TypeCodeConflict();
        }

        return CreatedAtAction(nameof(GetCustomerType), new { id = type.CustomerTypeId }, ToResponse(type));
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(CustomerTypeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CustomerTypeResponse>> UpdateCustomerType(
        int id,
        CustomerTypeUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var type = await dbContext.CustomerTypes
            .SingleOrDefaultAsync(item => item.CustomerTypeId == id, cancellationToken);
        if (type is null)
        {
            return NotFound();
        }

        var code = request.TypeCode.Trim();
        var name = request.TypeName.Trim();
        if (code.Length == 0 || name.Length == 0)
        {
            return CatalogControllerHelpers.InvalidReference("Type code and type name are required.");
        }

        if (await dbContext.CustomerTypes.AnyAsync(
                item => item.CustomerTypeId != id && item.TypeCode == code,
                cancellationToken))
        {
            return TypeCodeConflict();
        }

        type.TypeCode = code;
        type.TypeName = name;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            CatalogControllerHelpers.IsUniqueViolation(exception, "IX_CustomerTypes_TypeCode"))
        {
            return TypeCodeConflict();
        }

        return Ok(ToResponse(type));
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteCustomerType(int id, CancellationToken cancellationToken)
    {
        var type = await dbContext.CustomerTypes
            .SingleOrDefaultAsync(item => item.CustomerTypeId == id, cancellationToken);
        if (type is null)
        {
            return NotFound();
        }

        if (await dbContext.Customers.AnyAsync(item => item.CustomerTypeId == id, cancellationToken))
        {
            return CatalogControllerHelpers.InUseConflict(
                "The customer type cannot be deleted while customers use it.");
        }

        dbContext.CustomerTypes.Remove(type);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (CatalogControllerHelpers.IsForeignKeyViolation(exception))
        {
            return CatalogControllerHelpers.InUseConflict(
                "The customer type cannot be deleted while customers use it.");
        }

        return NoContent();
    }

    private ConflictObjectResult TypeCodeConflict()
    {
        return CatalogControllerHelpers.InUseConflict("A customer type with this code already exists.");
    }

    private static CustomerTypeResponse ToResponse(CustomerType type)
    {
        return new CustomerTypeResponse(type.CustomerTypeId, type.TypeCode, type.TypeName);
    }
}
