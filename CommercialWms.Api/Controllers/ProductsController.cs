using System.Data;
using CommercialWms.Api.Contracts.Common;
using CommercialWms.Api.Contracts.Products;
using CommercialWms.Api.Data;
using CommercialWms.Api.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CommercialWms.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class ProductsController(CommercialWmsDbContext dbContext) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ProductResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ProductResponse>>> GetProducts(
        [FromQuery] CatalogListQuery query,
        CancellationToken cancellationToken)
    {
        var products = dbContext.Products.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            products = products.Where(product =>
                product.SKU.Contains(search)
                || product.ProductName.Contains(search)
                || (product.Barcode != null && product.Barcode.Contains(search)));
        }

        if (query.IsActive.HasValue)
        {
            products = products.Where(product => product.IsActive == query.IsActive.Value);
        }

        var totalCount = await products.CountAsync(cancellationToken);
        var result = await products
            .OrderBy(product => product.ProductId)
            .ApplyCatalogPaging(query, totalCount, Response.Headers)
            .ToListAsync(cancellationToken);

        var productIds = result.Select(product => product.ProductId).ToArray();
        var baseUnitRows = await dbContext.ProductUnits.AsNoTracking()
            .Where(link => productIds.Contains(link.ProductId) && link.IsBaseUnit)
            .Select(link => new { link.ProductId, link.UnitId })
            .ToListAsync(cancellationToken);
        var baseUnitIds = baseUnitRows
            .GroupBy(row => row.ProductId)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().UnitId);
        return Ok(result.Select(product => ToResponse(
            product,
            baseUnitIds.TryGetValue(product.ProductId, out var unitId) ? unitId : null)).ToArray());
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ProductResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductResponse>> GetProduct(int id, CancellationToken cancellationToken)
    {
        var product = await dbContext.Products
            .AsNoTracking()
            .SingleOrDefaultAsync(product => product.ProductId == id, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        var baseUnits = await dbContext.ProductUnits.AsNoTracking()
            .Where(link => link.ProductId == id && link.IsBaseUnit)
            .Select(link => link.UnitId)
            .Take(2)
            .ToListAsync(cancellationToken);
        var response = ToResponse(
            product,
            baseUnits.Count == 1 ? baseUnits[0] : null);

        return Ok(response);
    }

    [HttpGet("{id:int}/details")]
    [ProducesResponseType(typeof(ProductDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductDetailResponse>> GetProductDetails(
        int id,
        CancellationToken cancellationToken)
    {
        var product = await dbContext.Products.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ProductId == id, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        var mappings = await (
            from link in dbContext.ProductUnits.AsNoTracking()
            join unit in dbContext.Units.AsNoTracking() on link.UnitId equals unit.UnitId
            where link.ProductId == id
            orderby link.IsBaseUnit descending, unit.UnitName
            select new ProductUnitDetailResponse(
                link.UnitId,
                unit.UnitCode,
                unit.UnitName,
                link.ConversionToBase,
                link.IsBaseUnit)).ToListAsync(cancellationToken);
        var baseUnitIds = mappings.Where(mapping => mapping.IsBaseUnit)
            .Select(mapping => mapping.UnitId)
            .Take(2)
            .ToArray();
        var storageRequirements = await dbContext.ProductStorageRequirements.AsNoTracking()
            .Where(item => item.ProductId == id)
            .OrderByDescending(item => item.EffectiveFrom)
            .Select(item => new ProductStorageRequirementResponse(
                item.MinTemperatureC,
                item.MaxTemperatureC,
                item.StorageNote,
                item.EffectiveFrom,
                item.EffectiveTo))
            .ToListAsync(cancellationToken);

        return Ok(new ProductDetailResponse(
            ToResponse(product, baseUnitIds.Length == 1 ? baseUnitIds[0] : null),
            mappings,
            storageRequirements));
    }

    [HttpGet("{id:int}/units")]
    [ProducesResponseType(typeof(ProductUnitsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductUnitsResponse>> GetProductUnits(
        int id,
        CancellationToken cancellationToken)
    {
        if (!await dbContext.Products.AnyAsync(product => product.ProductId == id, cancellationToken))
        {
            return NotFound();
        }

        var mappings = await (
            from link in dbContext.ProductUnits.AsNoTracking()
            join unit in dbContext.Units.AsNoTracking() on link.UnitId equals unit.UnitId
            where link.ProductId == id
            orderby link.IsBaseUnit descending, unit.UnitName
            select new
            {
                link.UnitId,
                unit.UnitCode,
                unit.UnitName,
                link.ConversionToBase,
                link.IsBaseUnit
            }).ToListAsync(cancellationToken);

        var usedUnitIds = await dbContext.PurchaseOrderDetails.AsNoTracking()
            .Where(line => line.ProductId == id)
            .Select(line => line.UnitId)
            .Concat(dbContext.SalesOrderDetails.AsNoTracking()
                .Where(line => line.ProductId == id)
                .Select(line => line.UnitId))
            .Concat(dbContext.GoodsReceiptDetails.AsNoTracking()
                .Where(line => line.ProductId == id)
                .Select(line => line.UnitId))
            .Concat(dbContext.ExternalDispatchDetails.AsNoTracking()
                .Where(line => line.ProductId == id)
                .Select(line => line.UnitId))
            .Distinct()
            .ToListAsync(cancellationToken);
        var used = usedUnitIds.ToHashSet();
        var hasHistory = await HasProductHistoryAsync(id, cancellationToken);

        return Ok(new ProductUnitsResponse(
            id,
            !hasHistory,
            mappings.Select(mapping => new ProductUnitManagementResponse(
                mapping.UnitId,
                mapping.UnitCode,
                mapping.UnitName,
                mapping.ConversionToBase,
                mapping.IsBaseUnit,
                used.Contains(mapping.UnitId))).ToArray()));
    }

    [HttpPost]
    [ProducesResponseType(typeof(ProductResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductResponse>> CreateProduct(
        [FromBody] ProductCreateRequest request,
        CancellationToken cancellationToken)
    {
        var sku = request.SKU.Trim();
        var barcode = NormalizeOptional(request.Barcode);

        var unitMappings = ResolveUnitMappings(request.UnitId, request.Units, null, out var unitsError);
        if (unitsError is not null)
        {
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, unitsError));
        }
        var resolvedUnitMappings = unitMappings!;

        var referenceError = await ValidateReferencesAsync(
            request.CategoryId,
            request.BrandId,
            request.UnitId,
            requireActiveBrand: true,
            requireActiveUnit: true,
            cancellationToken);
        if (referenceError is not null)
        {
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, referenceError));
        }

        var unitReferenceError = await ValidateUnitMappingsAsync(
            resolvedUnitMappings,
            [],
            cancellationToken);
        if (unitReferenceError is not null)
        {
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, unitReferenceError));
        }

        if (await dbContext.Products.AnyAsync(product => product.SKU == sku, cancellationToken))
        {
            return SkuConflict();
        }

        if (barcode is not null
            && await dbContext.Products.AnyAsync(product => product.Barcode == barcode, cancellationToken))
        {
            return BarcodeConflict();
        }

        var product = new Product
        {
            SKU = sku,
            ProductName = request.ProductName.Trim(),
            CategoryId = request.CategoryId,
            BrandId = request.BrandId,
            Barcode = barcode,
            Description = request.Description,
            IsPerishable = request.IsPerishable ?? true,
            IsActive = request.IsActive ?? true
        };

        dbContext.Products.Add(product);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ProductUnits.AddRange(resolvedUnitMappings.Select(mapping => new ProductUnit
            {
                ProductId = product.ProductId,
                UnitId = mapping.UnitId,
                ConversionToBase = mapping.ConversionToBase,
                IsBaseUnit = mapping.IsBaseUnit
            }));
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsProductUniqueConstraintViolation(exception, "IX_Products_SKU"))
        {
            return SkuConflict();
        }
        catch (DbUpdateException exception) when (IsProductUniqueConstraintViolation(exception, "IX_Products_Barcode"))
        {
            return BarcodeConflict();
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            return BadRequest(CreateProblem(
                StatusCodes.Status400BadRequest,
                "The specified category, brand, or unit does not exist."));
        }
        catch (DbUpdateException exception) when (IsProductUnitUniqueConstraintViolation(exception))
        {
            return BadRequest(CreateProblem(
                StatusCodes.Status400BadRequest,
                "A product cannot contain the same unit more than once."));
        }

        var response = ToResponse(product, request.UnitId);
        return CreatedAtAction(nameof(GetProduct), new { id = product.ProductId }, response);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ProductResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProductResponse>> UpdateProduct(
        int id,
        [FromBody] ProductUpdateRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        var product = await dbContext.Products
            .SingleOrDefaultAsync(product => product.ProductId == id, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        var sku = request.SKU.Trim();
        var barcode = NormalizeOptional(request.Barcode);
        var referenceError = await ValidateReferencesAsync(
            request.CategoryId,
            request.BrandId,
            request.UnitId,
            requireActiveBrand: false,
            requireActiveUnit: false,
            cancellationToken);
        if (referenceError is not null)
        {
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, referenceError));
        }

        if (await dbContext.Products.AnyAsync(
                existing => existing.ProductId != id && existing.SKU == sku,
                cancellationToken))
        {
            return SkuConflict();
        }

        if (barcode is not null
            && await dbContext.Products.AnyAsync(
                existing => existing.ProductId != id && existing.Barcode == barcode,
                cancellationToken))
        {
            return BarcodeConflict();
        }

        var currentMappings = await dbContext.ProductUnits
            .Where(link => link.ProductId == id)
            .ToListAsync(cancellationToken);
        var currentBaseUnits = currentMappings.Where(link => link.IsBaseUnit).ToArray();
        var hasProductHistory = await HasProductHistoryAsync(id, cancellationToken);
        if (currentBaseUnits.Length != 1 && (hasProductHistory || request.Units is null))
        {
            return Conflict(CreateProblem(
                StatusCodes.Status409Conflict,
                "The product has no unambiguous base unit. Select a base unit and define every conversion explicitly before updating it."));
        }

        var unitMappings = ResolveUnitMappings(
            request.UnitId,
            request.Units,
            currentMappings,
            out var unitsError);
        if (unitsError is not null)
        {
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, unitsError));
        }
        var resolvedUnitMappings = unitMappings!;

        var unitReferenceError = await ValidateUnitMappingsAsync(
            resolvedUnitMappings,
            currentMappings,
            cancellationToken);
        if (unitReferenceError is not null)
        {
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, unitReferenceError));
        }

        var requestedBaseUnitId = resolvedUnitMappings.Single(mapping => mapping.IsBaseUnit).UnitId;
        if ((currentBaseUnits.Length != 1 || requestedBaseUnitId != currentBaseUnits[0].UnitId)
            && hasProductHistory)
        {
            return Conflict(CreateProblem(
                StatusCodes.Status409Conflict,
                "The base unit cannot be changed after product transactions or inventory history exist."));
        }

        foreach (var existing in currentMappings)
        {
            var replacement = resolvedUnitMappings.SingleOrDefault(mapping => mapping.UnitId == existing.UnitId);
            var mappingChanged = replacement is null
                || replacement.ConversionToBase != existing.ConversionToBase
                || replacement.IsBaseUnit != existing.IsBaseUnit;
            if (mappingChanged && await IsProductUnitInUseAsync(id, existing.UnitId, cancellationToken))
            {
                return Conflict(CreateProblem(
                    StatusCodes.Status409Conflict,
                    $"Unit {existing.UnitId} cannot be removed or changed because it is used by transaction history."));
            }
        }

        product.SKU = sku;
        product.ProductName = request.ProductName.Trim();
        product.CategoryId = request.CategoryId;
        product.BrandId = request.BrandId;
        product.Barcode = barcode;
        product.Description = request.Description;
        product.IsPerishable = request.IsPerishable;
        product.IsActive = request.IsActive;

        try
        {
            SynchronizeProductUnits(id, currentMappings, resolvedUnitMappings);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsProductUniqueConstraintViolation(exception, "IX_Products_SKU"))
        {
            return SkuConflict();
        }
        catch (DbUpdateException exception) when (IsProductUniqueConstraintViolation(exception, "IX_Products_Barcode"))
        {
            return BarcodeConflict();
        }
        catch (DbUpdateException exception) when (IsProductUnitUniqueConstraintViolation(exception))
        {
            return BadRequest(CreateProblem(
                StatusCodes.Status400BadRequest,
                "A product cannot contain the same unit more than once."));
        }

        return Ok(ToResponse(product, requestedBaseUnitId));
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteProduct(int id, CancellationToken cancellationToken)
    {
        var product = await dbContext.Products
            .SingleOrDefaultAsync(product => product.ProductId == id, cancellationToken);
        if (product is null)
        {
            return NotFound();
        }

        if (await IsProductReferencedAsync(id, cancellationToken))
        {
            return ProductInUseConflict();
        }

        dbContext.Products.Remove(product);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsForeignKeyViolation(exception))
        {
            return ProductInUseConflict();
        }

        return NoContent();
    }

    private async Task<string?> ValidateReferencesAsync(
        int categoryId,
        int? brandId,
        int unitId,
        bool requireActiveBrand,
        bool requireActiveUnit,
        CancellationToken cancellationToken)
    {
        if (!await dbContext.ProductCategories.AnyAsync(category => category.CategoryId == categoryId, cancellationToken))
        {
            return $"Product category {categoryId} was not found.";
        }

        if (brandId.HasValue)
        {
            var brandIsActive = await dbContext.Brands
                .Where(brand => brand.BrandId == brandId.Value)
                .Select(brand => (bool?)brand.IsActive)
                .SingleOrDefaultAsync(cancellationToken);

            if (!brandIsActive.HasValue)
            {
                return $"Brand {brandId.Value} was not found.";
            }

            if (requireActiveBrand && !brandIsActive.Value)
            {
                return $"Brand {brandId.Value} is inactive and cannot be assigned to a new product.";
            }
        }

        var unitIsActive = await dbContext.Units
            .Where(unit => unit.UnitId == unitId)
            .Select(unit => (bool?)unit.IsActive)
            .SingleOrDefaultAsync(cancellationToken);
        if (!unitIsActive.HasValue)
        {
            return $"Unit {unitId} was not found.";
        }

        if (requireActiveUnit && !unitIsActive.Value)
        {
            return $"Unit {unitId} is inactive and cannot be assigned to a product.";
        }

        return null;
    }

    private async Task<string?> ValidateUnitMappingsAsync(
        IReadOnlyList<ProductUnitInputRequest> requested,
        IReadOnlyList<ProductUnit> existing,
        CancellationToken cancellationToken)
    {
        var requestedIds = requested.Select(mapping => mapping.UnitId).ToArray();
        var unitRows = await dbContext.Units
            .Where(unit => requestedIds.Contains(unit.UnitId))
            .Select(unit => new { unit.UnitId, unit.UnitName, unit.IsActive })
            .ToListAsync(cancellationToken);
        if (unitRows.Count != requestedIds.Distinct().Count())
        {
            return "One or more selected units do not exist.";
        }

        if (unitRows.Select(unit => unit.UnitName.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != unitRows.Count)
        {
            return "A product cannot contain different units with the same name.";
        }

        foreach (var mapping in requested)
        {
            var unit = unitRows.Single(row => row.UnitId == mapping.UnitId);
            var unchangedExistingMapping = existing.Any(row =>
                row.UnitId == mapping.UnitId
                && row.ConversionToBase == mapping.ConversionToBase
                && row.IsBaseUnit == mapping.IsBaseUnit);
            if (!unit.IsActive && !unchangedExistingMapping)
            {
                return $"Inactive unit {mapping.UnitId} cannot be added or changed.";
            }
        }

        return null;
    }

    private static IReadOnlyList<ProductUnitInputRequest>? ResolveUnitMappings(
        int baseUnitId,
        IReadOnlyList<ProductUnitInputRequest>? requested,
        IReadOnlyList<ProductUnit>? existing,
        out string? error)
    {
        error = null;
        IReadOnlyList<ProductUnitInputRequest> mappings;
        if (requested is null)
        {
            if (existing is { Count: > 0 })
            {
                mappings = existing.Select(link => new ProductUnitInputRequest
                {
                    UnitId = link.UnitId,
                    ConversionToBase = link.ConversionToBase,
                    IsBaseUnit = link.IsBaseUnit
                }).ToArray();
            }
            else
            {
                mappings =
                [
                    new ProductUnitInputRequest
                    {
                        UnitId = baseUnitId,
                        ConversionToBase = 1,
                        IsBaseUnit = true
                    }
                ];
            }
        }
        else
        {
            mappings = requested;
        }

        if (mappings.Count == 0
            || mappings.Count(mapping => mapping.IsBaseUnit) != 1
            || mappings.Any(mapping => mapping.UnitId <= 0
                || mapping.ConversionToBase <= 0
                || mapping.ConversionToBase > 999999999999.999999m
                || mapping.ConversionToBase != decimal.Round(mapping.ConversionToBase, 6))
            || mappings.Select(mapping => mapping.UnitId).Distinct().Count() != mappings.Count)
        {
            error = "Configure one base unit and unique unit associations with positive conversion ratios using at most six decimal places.";
            return null;
        }

        var baseMapping = mappings.Single(mapping => mapping.IsBaseUnit);
        if (baseMapping.UnitId != baseUnitId || baseMapping.ConversionToBase != 1)
        {
            error = "The selected base unit must match UnitId and have a conversion ratio of exactly 1.";
            return null;
        }

        return mappings;
    }

    private void SynchronizeProductUnits(
        int productId,
        IReadOnlyList<ProductUnit> existing,
        IReadOnlyList<ProductUnitInputRequest> requested)
    {
        var requestedIds = requested.Select(mapping => mapping.UnitId).ToHashSet();
        dbContext.ProductUnits.RemoveRange(existing.Where(link => !requestedIds.Contains(link.UnitId)));
        foreach (var mapping in requested)
        {
            var existingLink = existing.SingleOrDefault(link => link.UnitId == mapping.UnitId);
            if (existingLink is null)
            {
                dbContext.ProductUnits.Add(new ProductUnit
                {
                    ProductId = productId,
                    UnitId = mapping.UnitId,
                    ConversionToBase = mapping.ConversionToBase,
                    IsBaseUnit = mapping.IsBaseUnit
                });
            }
            else
            {
                existingLink.ConversionToBase = mapping.ConversionToBase;
                existingLink.IsBaseUnit = mapping.IsBaseUnit;
            }
        }
    }

    private async Task<bool> IsProductUnitInUseAsync(
        int productId,
        int unitId,
        CancellationToken cancellationToken)
    {
        return await dbContext.PurchaseOrderDetails.AnyAsync(
                line => line.ProductId == productId && line.UnitId == unitId,
                cancellationToken)
            || await dbContext.SalesOrderDetails.AnyAsync(
                line => line.ProductId == productId && line.UnitId == unitId,
                cancellationToken)
            || await dbContext.GoodsReceiptDetails.AnyAsync(
                line => line.ProductId == productId && line.UnitId == unitId,
                cancellationToken)
            || await dbContext.ExternalDispatchDetails.AnyAsync(
                detail => detail.ProductId == productId && detail.UnitId == unitId,
                cancellationToken);
    }

    private async Task<bool> HasProductHistoryAsync(int productId, CancellationToken cancellationToken)
    {
        return await dbContext.PurchaseOrderDetails.AnyAsync(line => line.ProductId == productId, cancellationToken)
            || await dbContext.SalesOrderDetails.AnyAsync(line => line.ProductId == productId, cancellationToken)
            || await dbContext.GoodsReceiptDetails.AnyAsync(line => line.ProductId == productId, cancellationToken)
            || await dbContext.InventoryLots.AnyAsync(lot => lot.ProductId == productId, cancellationToken)
            || await dbContext.ProductWarehousePolicies.AnyAsync(policy => policy.ProductId == productId, cancellationToken)
            || await dbContext.PurchasePriceHistories.AnyAsync(history => history.ProductId == productId, cancellationToken)
            || await dbContext.StockTransferDetails.AnyAsync(detail => detail.ProductId == productId, cancellationToken)
            || await dbContext.WmsRequestLines.AnyAsync(line => line.ProductId == productId, cancellationToken)
            || await dbContext.StockAdjustmentDetails.AnyAsync(detail => detail.ProductId == productId, cancellationToken)
            || await dbContext.CustomerReturnDetails.AnyAsync(detail => detail.ProductId == productId, cancellationToken)
            || await dbContext.ExternalDispatchDetails.AnyAsync(detail => detail.ProductId == productId, cancellationToken);
    }

    private async Task<bool> IsProductReferencedAsync(int id, CancellationToken cancellationToken)
    {
        return await dbContext.CustomerReturnDetails.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.GoodsReceiptDetails.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.InventoryLots.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.ProductStorageRequirements.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.ProductUnits.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.ProductWarehousePolicies.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.PurchaseOrderDetails.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.PurchasePriceHistories.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.SalesOrderDetails.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.StockAdjustmentDetails.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.StockTransferDetails.AnyAsync(item => item.ProductId == id, cancellationToken)
            || await dbContext.SupplierProducts.AnyAsync(item => item.ProductId == id, cancellationToken);
    }

    private static ProductResponse ToResponse(Product product, int? unitId)
    {
        return new ProductResponse(
            product.ProductId,
            product.SKU,
            product.ProductName,
            product.CategoryId,
            unitId,
            product.BrandId,
            product.Barcode,
            product.Description,
            product.IsPerishable,
            product.IsActive,
            product.CreatedAt);
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static bool IsProductUniqueConstraintViolation(DbUpdateException exception, string indexName)
    {
        return exception.GetBaseException() is SqlException { Number: 2601 or 2627 } sqlException
            && sqlException.Message.Contains(indexName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsForeignKeyViolation(DbUpdateException exception)
    {
        return exception.GetBaseException() is SqlException { Number: 547 };
    }

    private static bool IsProductUnitUniqueConstraintViolation(DbUpdateException exception)
    {
        return exception.GetBaseException() is SqlException { Number: 2601 or 2627 };
    }

    private ConflictObjectResult SkuConflict()
    {
        return Conflict(CreateProblem(StatusCodes.Status409Conflict, "A product with this SKU already exists."));
    }

    private ConflictObjectResult BarcodeConflict()
    {
        return Conflict(CreateProblem(StatusCodes.Status409Conflict, "A product with this barcode already exists."));
    }

    private ConflictObjectResult ProductInUseConflict()
    {
        return Conflict(CreateProblem(
            StatusCodes.Status409Conflict,
            "The product cannot be deleted because it is referenced by other records."));
    }

    private static ProblemDetails CreateProblem(int status, string detail)
    {
        return new ProblemDetails
        {
            Status = status,
            Title = status == StatusCodes.Status409Conflict ? "Conflict" : "Invalid product reference",
            Detail = detail
        };
    }
}
