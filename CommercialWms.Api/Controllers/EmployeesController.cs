using CommercialWms.Api.Contracts.Employees;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SystemAdmin)]
[Route("api/admin/employees")]
public sealed class EmployeesController(CommercialWmsDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<EmployeeResponse>>> GetEmployees(
        CancellationToken cancellationToken)
    {
        var employees = await dbContext.Employees
            .AsNoTracking()
            .OrderBy(item => item.EmployeeCode)
            .Select(item => new EmployeeResponse(
                item.EmployeeId,
                item.EmployeeCode,
                item.FullName,
                item.Email,
                item.Phone,
                item.JobTitle,
                item.IsActive))
            .ToListAsync(cancellationToken);
        return Ok(employees);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<EmployeeResponse>> GetEmployee(
        int id,
        CancellationToken cancellationToken)
    {
        var employee = await dbContext.Employees
            .AsNoTracking()
            .SingleOrDefaultAsync(item => item.EmployeeId == id, cancellationToken);
        return employee is null ? NotFound() : Ok(ToResponse(employee));
    }

    [HttpPost]
    public async Task<ActionResult<EmployeeResponse>> CreateEmployee(
        EmployeeCreateRequest request,
        CancellationToken cancellationToken)
    {
        var employee = new Employee
        {
            EmployeeCode = request.EmployeeCode.Trim(),
            FullName = request.FullName.Trim(),
            Email = NormalizeOptional(request.Email),
            Phone = NormalizeOptional(request.Phone),
            JobTitle = NormalizeOptional(request.JobTitle)
        };
        dbContext.Employees.Add(employee);
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "Create",
            "Employee",
            null,
            null,
            new { employee.EmployeeCode, employee.FullName, employee.Email }));
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            CatalogControllerHelpers.IsUniqueViolation(exception, "IX_Employees_EmployeeCode"))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Employee code already exists."
            });
        }

        return CreatedAtAction(
            nameof(GetEmployee),
            new { id = employee.EmployeeId },
            ToResponse(employee));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<EmployeeResponse>> UpdateEmployee(
        int id,
        EmployeeUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var employee = await dbContext.Employees
            .SingleOrDefaultAsync(item => item.EmployeeId == id, cancellationToken);
        if (employee is null)
        {
            return NotFound();
        }

        var oldValues = new { employee.FullName, employee.Email, employee.Phone, employee.JobTitle, employee.IsActive };
        employee.FullName = request.FullName.Trim();
        employee.Email = NormalizeOptional(request.Email);
        employee.Phone = NormalizeOptional(request.Phone);
        employee.JobTitle = NormalizeOptional(request.JobTitle);
        employee.IsActive = request.IsActive;
        var linkedAccount = await dbContext.ApplicationUsers
            .SingleOrDefaultAsync(item => item.EmployeeId == id, cancellationToken);
        if (!employee.IsActive && linkedAccount is not null)
        {
            linkedAccount.IsActive = false;
            linkedAccount.LockoutEnabled = true;
            linkedAccount.LockoutEnd = DateTimeOffset.MaxValue;
        }
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "Update",
            "Employee",
            employee.EmployeeId.ToString(),
            oldValues,
            new
            {
                employee.FullName,
                employee.Email,
                employee.Phone,
                employee.JobTitle,
                employee.IsActive,
                LoginDisabled = !employee.IsActive && linkedAccount is not null
            }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(employee));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeactivateEmployee(int id, CancellationToken cancellationToken)
    {
        var employee = await dbContext.Employees
            .SingleOrDefaultAsync(item => item.EmployeeId == id, cancellationToken);
        if (employee is null)
        {
            return NotFound();
        }

        employee.IsActive = false;
        var linkedAccount = await dbContext.ApplicationUsers
            .SingleOrDefaultAsync(item => item.EmployeeId == id, cancellationToken);
        if (linkedAccount is not null)
        {
            linkedAccount.IsActive = false;
            linkedAccount.LockoutEnabled = true;
            linkedAccount.LockoutEnd = DateTimeOffset.MaxValue;
        }

        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "Deactivate",
            "Employee",
            employee.EmployeeId.ToString(),
            new { IsActive = true },
            new { IsActive = false, LoginDisabled = linkedAccount is not null }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private static EmployeeResponse ToResponse(Employee employee) =>
        new(
            employee.EmployeeId,
            employee.EmployeeCode,
            employee.FullName,
            employee.Email,
            employee.Phone,
            employee.JobTitle,
            employee.IsActive);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
