using CommercialWms.Api.Contracts.Common;
using CommercialWms.Api.Contracts.Customers;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Route("api/customers")]
public sealed class CustomersController(CommercialWmsDbContext dbContext) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CustomerResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CustomerResponse>>> GetCustomers(
        [FromQuery] CatalogListQuery query,
        CancellationToken cancellationToken)
    {
        var customers = from customer in dbContext.Customers.AsNoTracking()
                        join type in dbContext.CustomerTypes.AsNoTracking()
                            on customer.CustomerTypeId equals type.CustomerTypeId
                        select new { Customer = customer, Type = type };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            customers = customers.Where(item =>
                item.Customer.CustomerCode.Contains(search)
                || item.Customer.CustomerName.Contains(search)
                || (item.Customer.TaxCode != null && item.Customer.TaxCode.Contains(search))
                || (item.Customer.Email != null && item.Customer.Email.Contains(search))
                || (item.Customer.Phone != null && item.Customer.Phone.Contains(search)));
        }

        if (query.IsActive.HasValue)
        {
            customers = customers.Where(item => item.Customer.IsActive == query.IsActive.Value);
        }

        var totalCount = await customers.CountAsync(cancellationToken);
        var result = await customers
            .OrderBy(item => item.Customer.CustomerName)
            .ThenBy(item => item.Customer.CustomerId)
            .ApplyCatalogPaging(query, totalCount, Response.Headers)
            .Select(item => ToResponse(item.Customer, item.Type))
            .ToListAsync(cancellationToken);

        return Ok(result);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(CustomerResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerResponse>> GetCustomer(int id, CancellationToken cancellationToken)
    {
        var result = await (
            from customer in dbContext.Customers.AsNoTracking()
            join type in dbContext.CustomerTypes.AsNoTracking()
                on customer.CustomerTypeId equals type.CustomerTypeId
            where customer.CustomerId == id
            select ToResponse(customer, type))
            .SingleOrDefaultAsync(cancellationToken);

        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    [ProducesResponseType(typeof(CustomerResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CustomerResponse>> CreateCustomer(
        CustomerCreateRequest request,
        CancellationToken cancellationToken)
    {
        var validationError = ValidateFields(
            request.CustomerCode,
            request.CustomerName,
            request.TaxCode,
            request.Phone,
            request.Email);
        if (validationError is not null)
        {
            return CatalogControllerHelpers.InvalidReference(validationError);
        }

        if (!await dbContext.CustomerTypes.AnyAsync(
                item => item.CustomerTypeId == request.CustomerTypeId,
                cancellationToken))
        {
            return CatalogControllerHelpers.InvalidReference(
                $"Customer type {request.CustomerTypeId} was not found.");
        }

        var code = request.CustomerCode.Trim();
        if (await dbContext.Customers.AnyAsync(item => item.CustomerCode == code, cancellationToken))
        {
            return CustomerCodeConflict();
        }

        var customer = new Customer
        {
            CustomerCode = code,
            CustomerName = request.CustomerName.Trim(),
            CustomerTypeId = request.CustomerTypeId,
            TaxCode = NormalizeOptional(request.TaxCode),
            Phone = NormalizeOptional(request.Phone),
            Email = NormalizeOptional(request.Email),
            IsActive = request.IsActive ?? true
        };
        dbContext.Customers.Add(customer);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            CatalogControllerHelpers.IsUniqueViolation(exception, "IX_Customers_CustomerCode"))
        {
            return CustomerCodeConflict();
        }
        catch (DbUpdateException exception) when (CatalogControllerHelpers.IsForeignKeyViolation(exception))
        {
            return CatalogControllerHelpers.InvalidReference(
                $"Customer type {request.CustomerTypeId} was not found.");
        }

        var type = await dbContext.CustomerTypes.AsNoTracking()
            .SingleAsync(item => item.CustomerTypeId == customer.CustomerTypeId, cancellationToken);
        return CreatedAtAction(nameof(GetCustomer), new { id = customer.CustomerId }, ToResponse(customer, type));
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(CustomerResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CustomerResponse>> UpdateCustomer(
        int id,
        CustomerUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var customer = await dbContext.Customers
            .SingleOrDefaultAsync(item => item.CustomerId == id, cancellationToken);
        if (customer is null)
        {
            return NotFound();
        }

        var validationError = ValidateFields(
            request.CustomerCode,
            request.CustomerName,
            request.TaxCode,
            request.Phone,
            request.Email);
        if (validationError is not null)
        {
            return CatalogControllerHelpers.InvalidReference(validationError);
        }

        if (!await dbContext.CustomerTypes.AnyAsync(
                item => item.CustomerTypeId == request.CustomerTypeId,
                cancellationToken))
        {
            return CatalogControllerHelpers.InvalidReference(
                $"Customer type {request.CustomerTypeId} was not found.");
        }

        var code = request.CustomerCode.Trim();
        if (await dbContext.Customers.AnyAsync(
                item => item.CustomerId != id && item.CustomerCode == code,
                cancellationToken))
        {
            return CustomerCodeConflict();
        }

        customer.CustomerCode = code;
        customer.CustomerName = request.CustomerName.Trim();
        customer.CustomerTypeId = request.CustomerTypeId;
        customer.TaxCode = NormalizeOptional(request.TaxCode);
        customer.Phone = NormalizeOptional(request.Phone);
        customer.Email = NormalizeOptional(request.Email);
        customer.IsActive = request.IsActive;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            CatalogControllerHelpers.IsUniqueViolation(exception, "IX_Customers_CustomerCode"))
        {
            return CustomerCodeConflict();
        }
        catch (DbUpdateException exception) when (CatalogControllerHelpers.IsForeignKeyViolation(exception))
        {
            return CatalogControllerHelpers.InvalidReference(
                $"Customer type {request.CustomerTypeId} was not found.");
        }

        var type = await dbContext.CustomerTypes.AsNoTracking()
            .SingleAsync(item => item.CustomerTypeId == customer.CustomerTypeId, cancellationToken);
        return Ok(ToResponse(customer, type));
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteCustomer(int id, CancellationToken cancellationToken)
    {
        var customer = await dbContext.Customers
            .SingleOrDefaultAsync(item => item.CustomerId == id, cancellationToken);
        if (customer is null)
        {
            return NotFound();
        }

        if (await dbContext.SalesOrders.AnyAsync(item => item.CustomerId == id, cancellationToken)
            || await dbContext.CustomerReturns.AnyAsync(item => item.CustomerId == id, cancellationToken)
            || await dbContext.Payments.AnyAsync(item => item.CustomerId == id, cancellationToken))
        {
            return CustomerInUseConflict();
        }

        if (await dbContext.CustomerAddresses.AnyAsync(item => item.CustomerId == id, cancellationToken))
        {
            return CatalogControllerHelpers.InUseConflict(
                "Delete or reassign the customer's addresses before deleting the customer.");
        }

        dbContext.Customers.Remove(customer);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (CatalogControllerHelpers.IsForeignKeyViolation(exception))
        {
            return CustomerInUseConflict();
        }

        return NoContent();
    }

    private ConflictObjectResult CustomerCodeConflict()
    {
        return CatalogControllerHelpers.InUseConflict("A customer with this code already exists.");
    }

    private ConflictObjectResult CustomerInUseConflict()
    {
        return CatalogControllerHelpers.InUseConflict(
            "The customer cannot be deleted because it is referenced by sales, returns, or payment records.");
    }

    private static string? ValidateFields(
        string code,
        string name,
        string? taxCode,
        string? phone,
        string? email)
    {
        if (code.Trim().Length == 0 || name.Trim().Length == 0)
        {
            return "Customer code and customer name are required.";
        }

        if (taxCode?.Length > 40 || phone?.Length > 30 || email?.Length > 150)
        {
            return "Tax code, phone, or email exceeds the maximum length.";
        }

        return null;
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static CustomerResponse ToResponse(Customer customer, CustomerType type)
    {
        return new CustomerResponse(
            customer.CustomerId,
            customer.CustomerCode,
            customer.CustomerName,
            customer.CustomerTypeId,
            type.TypeCode,
            type.TypeName,
            customer.TaxCode,
            customer.Phone,
            customer.Email,
            customer.IsActive);
    }
}
