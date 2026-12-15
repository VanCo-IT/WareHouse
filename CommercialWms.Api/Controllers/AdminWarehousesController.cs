using CommercialWms.Api.Contracts.Warehouses;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SystemAdmin)]
[Route("api/admin/warehouses")]
public sealed class AdminWarehousesController(CommercialWmsDbContext dbContext) : ControllerBase
{
    [HttpPut("{id:int}/hierarchy")]
    public async Task<ActionResult<WarehouseResponse>> UpdateHierarchy(
        int id,
        WarehouseHierarchyUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var warehouse = await dbContext.Warehouses
            .SingleOrDefaultAsync(item => item.WarehouseId == id, cancellationToken);
        if (warehouse is null)
        {
            return NotFound();
        }

        if (!WarehouseTypes.IsValid(request.WarehouseType))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid warehouse type."
            });
        }

        if (request.WarehouseType == WarehouseTypes.Branch)
        {
            if (!request.ParentWarehouseId.HasValue || request.ParentWarehouseId == id)
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "A branch warehouse must have a different central warehouse as its parent."
                });
            }

            var parent = await dbContext.Warehouses
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    item => item.WarehouseId == request.ParentWarehouseId.Value,
                    cancellationToken);
            if (parent is null || parent.WarehouseType != WarehouseTypes.Central)
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "The parent warehouse must be classified as Central."
                });
            }
        }
        else if (request.ParentWarehouseId.HasValue)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Only branch warehouses can have a parent."
            });
        }

        if (warehouse.WarehouseType == WarehouseTypes.Central
            && request.WarehouseType != WarehouseTypes.Central
            && await dbContext.Warehouses.AnyAsync(
                item => item.ParentWarehouseId == id,
                cancellationToken))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "A central warehouse with assigned branch warehouses cannot be reclassified."
            });
        }

        if (request.WarehouseType == WarehouseTypes.Branch
            && !await dbContext.Warehouses.AnyAsync(
                item => item.WarehouseId == request.ParentWarehouseId
                    && item.WarehouseType == WarehouseTypes.Central
                    && item.IsActive,
                cancellationToken))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The parent central warehouse must be active."
            });
        }

        var oldHierarchy = new { warehouse.WarehouseType, warehouse.ParentWarehouseId };
        warehouse.WarehouseType = request.WarehouseType;
        warehouse.ParentWarehouseId = request.ParentWarehouseId;
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "UpdateHierarchy",
            "Warehouse",
            warehouse.WarehouseId.ToString(),
            oldHierarchy,
            new { warehouse.WarehouseType, warehouse.ParentWarehouseId }));
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            CatalogControllerHelpers.IsUniqueViolation(exception, "UX_Warehouses_OneCentral"))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Only one central warehouse is permitted."
            });
        }

        return Ok(new WarehouseResponse(
            warehouse.WarehouseId,
            warehouse.WarehouseCode,
            warehouse.WarehouseName,
            warehouse.Address,
            warehouse.IsActive,
            warehouse.ParentWarehouseId,
            warehouse.WarehouseType));
    }

    [HttpGet("{id:int}/assignments")]
    public async Task<ActionResult<IReadOnlyList<WarehouseAssignmentResponse>>> GetAssignments(
        int id,
        CancellationToken cancellationToken)
    {
        if (!await dbContext.Warehouses.AnyAsync(
                item => item.WarehouseId == id,
                cancellationToken))
        {
            return NotFound();
        }

        var assignments = await (
            from assignment in dbContext.WarehouseEmployees.AsNoTracking()
            join employee in dbContext.Employees.AsNoTracking()
                on assignment.EmployeeId equals employee.EmployeeId
            where assignment.WarehouseId == id
            orderby assignment.AssignedTo == null descending, employee.EmployeeCode
            select new WarehouseAssignmentResponse(
                assignment.WarehouseEmployeeId,
                assignment.WarehouseId,
                employee.EmployeeId,
                employee.EmployeeCode,
                employee.FullName,
                assignment.AssignmentRole,
                assignment.AssignedFrom,
                assignment.AssignedTo))
            .ToListAsync(cancellationToken);
        return Ok(assignments);
    }

    [HttpPost("{id:int}/assignments")]
    public async Task<ActionResult<WarehouseAssignmentResponse>> CreateAssignment(
        int id,
        WarehouseAssignmentCreateRequest request,
        CancellationToken cancellationToken)
    {
        var warehouse = await dbContext.Warehouses
            .SingleOrDefaultAsync(item => item.WarehouseId == id, cancellationToken);
        if (warehouse is null)
        {
            return NotFound();
        }

        if (!warehouse.IsActive)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Employees cannot be assigned to an inactive warehouse."
            });
        }

        if (!WarehouseAssignmentRoles.IsValid(request.AssignmentRole)
            || request.AssignedFrom == default
            || request.AssignedFrom > DateOnly.FromDateTime(DateTime.UtcNow))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The assignment role or start date is invalid."
            });
        }

        var employee = await dbContext.Employees
            .AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.EmployeeId == request.EmployeeId && item.IsActive,
                cancellationToken);
        if (employee is null)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "An active employee is required."
            });
        }

        var hasActiveAssignment = await dbContext.WarehouseEmployees.AnyAsync(
            item => item.WarehouseId == id
                && item.EmployeeId == employee.EmployeeId
                && item.AssignedTo == null,
            cancellationToken);
        if (hasActiveAssignment)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The employee already has an active assignment to this warehouse."
            });
        }

        if (request.AssignmentRole == WarehouseAssignmentRoles.Manager
            && await dbContext.WarehouseEmployees.AnyAsync(
                item => item.WarehouseId == id
                    && item.AssignmentRole == WarehouseAssignmentRoles.Manager
                    && item.AssignedTo == null,
                cancellationToken))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The warehouse already has an active manager."
            });
        }

        var assignment = new WarehouseEmployee
        {
            WarehouseId = id,
            EmployeeId = employee.EmployeeId,
            AssignmentRole = request.AssignmentRole,
            AssignedFrom = request.AssignedFrom
        };
        dbContext.WarehouseEmployees.Add(assignment);
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "Assign",
            "WarehouseEmployee",
            null,
            null,
            new { assignment.WarehouseId, assignment.EmployeeId, assignment.AssignmentRole, assignment.AssignedFrom }));
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (
            CatalogControllerHelpers.IsUniqueViolation(
                exception,
                "UX_WarehouseEmployees_ActiveEmployee",
                "UX_WarehouseEmployees_ActiveManager"))
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The employee assignment conflicts with an existing active assignment."
            });
        }

        var response = new WarehouseAssignmentResponse(
            assignment.WarehouseEmployeeId,
            id,
            employee.EmployeeId,
            employee.EmployeeCode,
            employee.FullName,
            assignment.AssignmentRole,
            assignment.AssignedFrom,
            assignment.AssignedTo);
        return CreatedAtAction(
            nameof(GetAssignments),
            new { id },
            response);
    }

    [HttpDelete("{id:int}/assignments/{assignmentId:long}")]
    public async Task<IActionResult> EndAssignment(
        int id,
        long assignmentId,
        CancellationToken cancellationToken)
    {
        var assignment = await dbContext.WarehouseEmployees
            .SingleOrDefaultAsync(
                item => item.WarehouseEmployeeId == assignmentId
                    && item.WarehouseId == id,
                cancellationToken);
        if (assignment is null)
        {
            return NotFound();
        }

        if (assignment.AssignedTo.HasValue)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "The assignment has already ended."
            });
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (assignment.AssignedFrom > today)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "A future assignment cannot be ended before it starts."
            });
        }

        var oldValues = new { assignment.AssignedTo };
        assignment.AssignedTo = today;
        dbContext.AuditLogs.Add(AdminAuditLogFactory.Create(
            User,
            "EndAssignment",
            "WarehouseEmployee",
            assignment.WarehouseEmployeeId.ToString(),
            oldValues,
            new { assignment.AssignedTo }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
