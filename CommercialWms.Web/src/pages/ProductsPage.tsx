import { useEffect, useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import {
  DataTable,
  ErrorBanner,
  Icon,
  Modal,
  NoticeBanner,
  PageHeading,
  StatusBadge,
  ValidationSummary,
} from '../components/Ui'
import { useApiQuery } from '../hooks/useApiQuery'
import { ApiError, getErrorMessage } from '../services/apiClient'
import { apiRoutes, catalogApi } from '../services/catalogApi'
import type {
  BrandResponse,
  CategoryResponse,
  ProductCreateRequest,
  ProductDetailResponse,
  ProductInventorySummaryResponse,
  ProductResponse,
  ProductUpdateRequest,
  UnitResponse,
} from '../types/contracts'
import { inventoryApi } from '../services/inventoryApi'

type DialogProduct = ProductResponse | null | undefined
type ConversionUnitDraft = {
  unitId: string
  conversionToBase: string
  isInUse: boolean
}
const EMPTY_PRODUCTS: ProductResponse[] = []
const EMPTY_CATEGORIES: CategoryResponse[] = []
const EMPTY_BRANDS: BrandResponse[] = []
const EMPTY_UNITS: UnitResponse[] = []

function formatDetailDate(value: string | null) {
  if (!value) return '—'
  const date = new Date(`${value.slice(0, 10)}T00:00:00`)
  return Number.isNaN(date.getTime()) ? value : date.toLocaleDateString('vi-VN')
}

function formatQuantity(value: number | null) {
  return value === null ? '—' : value.toLocaleString('vi-VN', { maximumFractionDigits: 6 })
}

function ProductDetailsDialog({
  product,
  categories,
  brands,
  onClose,
}: {
  product: ProductResponse
  categories: CategoryResponse[]
  brands: BrandResponse[]
  onClose: () => void
}) {
  const [detail, setDetail] = useState<ProductDetailResponse | null>(null)
  const [stock, setStock] = useState<ProductInventorySummaryResponse | null>(null)
  const [detailLoading, setDetailLoading] = useState(true)
  const [stockLoading, setStockLoading] = useState(true)
  const [detailError, setDetailError] = useState<string | null>(null)
  const [stockError, setStockError] = useState<string | null>(null)
  const [stockForbidden, setStockForbidden] = useState(false)
  const [retry, setRetry] = useState(0)

  useEffect(() => {
    let active = true
    void catalogApi.getProductDetails(product.productId)
      .then((response) => {
        if (active) setDetail(response)
      })
      .catch((error: unknown) => {
        if (active) setDetailError(getErrorMessage(error))
      })
      .finally(() => {
        if (active) setDetailLoading(false)
      })

    void inventoryApi.productSummary(product.productId)
      .then((response) => {
        if (active) setStock(response)
      })
      .catch((error: unknown) => {
        if (!active) return
        if (error instanceof ApiError && error.status === 403) {
          setStockForbidden(true)
        } else {
          setStockError(getErrorMessage(error))
        }
      })
      .finally(() => {
        if (active) setStockLoading(false)
      })

    return () => {
      active = false
    }
  }, [product.productId, retry])

  function retryRequests() {
    setDetailLoading(true)
    setStockLoading(true)
    setDetailError(null)
    setStockError(null)
    setStockForbidden(false)
    setRetry((value) => value + 1)
  }

  const productInfo = detail?.product ?? product
  const baseUnit = detail?.units.find((unit) => unit.isBaseUnit)
  const categoryName = categories.find((category) => category.categoryId === productInfo.categoryId)?.categoryName
  const brandName = brands.find((brand) => brand.brandId === productInfo.brandId)?.brandName
  const baseUnitName = baseUnit?.unitName
    ?? unitsFallbackName(productInfo.unitId)

  function unitsFallbackName(unitId: number | null) {
    return unitId === null ? 'Chưa xác định' : `#${unitId}`
  }

  return (
    <Modal
      className="product-detail-modal"
      description={`Chi tiết danh mục và tồn kho hiện tại của ${productInfo.sku}.`}
      onClose={onClose}
      title="Chi tiết sản phẩm"
      wide
    >
      <div className="product-detail-content">
        <section className="product-detail-section">
          <h3>Thông tin cơ bản</h3>
          {detailError ? <ErrorBanner message={`Không tải được thông tin chi tiết: ${detailError}`} onRetry={retryRequests} /> : null}
          <div className="product-detail-grid">
            <div><span>Mã sản phẩm</span><strong>{productInfo.sku}</strong></div>
            <div><span>Tên sản phẩm</span><strong>{productInfo.productName}</strong></div>
            <div><span>Danh mục</span><strong>{categoryName ?? `#${productInfo.categoryId}`}</strong></div>
            <div><span>Thương hiệu</span><strong>{brandName ?? '—'}</strong></div>
            <div><span>Đơn vị cơ sở</span><strong>{baseUnit ? `${baseUnit.unitName} (${baseUnit.unitCode})` : baseUnitName}</strong></div>
            <div><span>Mã vạch</span><strong>{productInfo.barcode ?? '—'}</strong></div>
            <div><span>Trạng thái</span><strong>{productInfo.isActive ? 'Đang hoạt động' : 'Ngừng hoạt động'}</strong></div>
            <div><span>Bảo quản</span><strong>{productInfo.isPerishable ? 'Hàng dễ hỏng' : 'Thông thường'}</strong></div>
            <div className="product-detail-field-wide"><span>Mô tả</span><strong>{productInfo.description ?? 'Chưa có mô tả.'}</strong></div>
          </div>
        </section>

        <section className="product-detail-section">
          <h3>Đơn vị và quy đổi</h3>
          {detailLoading ? <p className="product-detail-empty">Đang tải đơn vị quy đổi…</p> : null}
          {!detailLoading && detail && detail.units.length === 0
            ? <p className="product-detail-empty">Chưa có dữ liệu đơn vị quy đổi.</p>
            : null}
          {detail && detail.units.length > 0 ? (
            <div className="product-detail-list">
              {detail.units.map((unit) => (
                <div className="product-detail-list-row" key={unit.unitId}>
                  <strong>{unit.unitName} ({unit.unitCode}){unit.isBaseUnit ? ' · Cơ sở' : ''}</strong>
                  <span>
                    {unit.isBaseUnit
                      ? `1 ${unit.unitName} = 1 ${unit.unitName}`
                      : `1 ${unit.unitName} = ${formatQuantity(unit.conversionToBase)} ${baseUnit?.unitName ?? 'đơn vị cơ sở'}`}
                  </span>
                </div>
              ))}
            </div>
          ) : null}
        </section>

        <section className="product-detail-section">
          <h3>Thông tin bảo quản chi tiết</h3>
          {detailLoading ? <p className="product-detail-empty">Đang tải thông tin bảo quản…</p> : null}
          {!detailLoading && detail && detail.storageRequirements.length === 0
            ? <p className="product-detail-empty">Chưa có thông tin bảo quản chi tiết.</p>
            : null}
          {detail && detail.storageRequirements.length > 0 ? (
            <div className="product-detail-list">
              {detail.storageRequirements.map((requirement, index) => (
                <div className="product-detail-list-row" key={`${requirement.effectiveFrom}-${index}`}>
                  <strong>
                    {requirement.minTemperatureC === null && requirement.maxTemperatureC === null
                      ? 'Nhiệt độ: không quy định'
                      : `${requirement.minTemperatureC ?? '—'}°C đến ${requirement.maxTemperatureC ?? '—'}°C`}
                  </strong>
                  <span>{requirement.storageNote ?? 'Không có ghi chú'} · Hiệu lực {formatDetailDate(requirement.effectiveFrom)} – {formatDetailDate(requirement.effectiveTo)}</span>
                </div>
              ))}
            </div>
          ) : null}
        </section>

        <section className="product-detail-section">
          <h3>Tồn kho thực tế{stock?.baseUnitName ? ` · ${stock.baseUnitName}` : ''}</h3>
          {stockLoading ? <p className="product-detail-empty">Đang tải số liệu tồn kho…</p> : null}
          {stockForbidden ? (
            <p className="product-detail-empty" role="status">Bạn không có quyền xem tồn kho theo phạm vi kho được phân công.</p>
          ) : null}
          {stockError ? <ErrorBanner message={`Không tải được tồn kho: ${stockError}`} onRetry={retryRequests} /> : null}
          {stock && stock.totalOnHand === null
            ? <p className="product-detail-empty">Chưa có dữ liệu tồn kho.</p>
            : null}
          {stock && stock.totalOnHand !== null ? (
            <>
              <div className="product-detail-stock-totals">
                <div><span>Tổng tồn</span><strong>{formatQuantity(stock.totalOnHand)}</strong></div>
                <div><span>Đang giữ chỗ</span><strong>{formatQuantity(stock.totalReserved)}</strong></div>
                <div><span>Khả dụng</span><strong>{formatQuantity(stock.totalAvailable)}</strong></div>
              </div>
              <div className="table-scroll">
                <table className="data-table product-detail-stock-table">
                  <thead>
                    <tr>
                      <th scope="col">Kho</th>
                      <th className="align-right" scope="col">Tổng tồn</th>
                      <th className="align-right" scope="col">Giữ chỗ</th>
                      <th className="align-right" scope="col">Khả dụng</th>
                    </tr>
                  </thead>
                  <tbody>
                    {stock.warehouses.map((warehouse) => (
                      <tr key={warehouse.warehouseId}>
                        <td><strong>{warehouse.warehouseName}</strong><small className="code-text">{warehouse.warehouseCode}</small></td>
                        <td className="align-right">{formatQuantity(warehouse.quantityOnHand)}</td>
                        <td className="align-right">{formatQuantity(warehouse.quantityReserved)}</td>
                        <td className="align-right">{formatQuantity(warehouse.quantityAvailable)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <p className="product-detail-unit-note">Số lượng được chuẩn hóa theo đơn vị cơ sở: {stock.baseUnitName ?? 'chưa xác định'}.</p>
            </>
          ) : null}
        </section>
      </div>
    </Modal>
  )
}

function ProductDialog({
  product,
  categories,
  brands,
  units,
  onClose,
  onSaved,
}: {
  product: ProductResponse | null
  categories: CategoryResponse[]
  brands: BrandResponse[]
  units: UnitResponse[]
  onClose: () => void
  onSaved: () => void
}) {
  const [sku, setSku] = useState(product?.sku ?? '')
  const [productName, setProductName] = useState(product?.productName ?? '')
  const [categoryId, setCategoryId] = useState(product ? String(product.categoryId) : '')
  const [unitId, setUnitId] = useState(product?.unitId ? String(product.unitId) : '')
  const [conversionUnits, setConversionUnits] = useState<ConversionUnitDraft[]>([])
  const [canChangeBaseUnit, setCanChangeBaseUnit] = useState(!product)
  const [unitsLoading, setUnitsLoading] = useState(Boolean(product))
  const [brandId, setBrandId] = useState(
    product?.brandId === null || product?.brandId === undefined ? '' : String(product.brandId),
  )
  const [barcode, setBarcode] = useState(product?.barcode ?? '')
  const [description, setDescription] = useState(product?.description ?? '')
  const [isPerishable, setIsPerishable] = useState(product?.isPerishable ?? false)
  const [isActive, setIsActive] = useState(product?.isActive ?? true)
  const [saving, setSaving] = useState(false)
  const [formError, setFormError] = useState<string | null>(null)
  const [validationMessages, setValidationMessages] = useState<string[]>([])

  useEffect(() => {
    if (!product) {
      return
    }

    let active = true
    void catalogApi.getProductUnits(product.productId)
      .then((configuration) => {
        if (!active) return
        const baseUnits = configuration.units.filter((unit) => unit.isBaseUnit)
        if (baseUnits.length !== 1) {
          if (!configuration.canChangeBaseUnit) {
            setFormError('Sản phẩm chưa có chính xác một đơn vị cơ sở và đã có lịch sử. Không thể tự suy đoán đơn vị.')
            return
          }
          setUnitId('')
          setConversionUnits([])
          setCanChangeBaseUnit(true)
          return
        }

        setUnitId(String(baseUnits[0].unitId))
        setCanChangeBaseUnit(configuration.canChangeBaseUnit)
        setConversionUnits(configuration.units
          .filter((unit) => !unit.isBaseUnit)
          .map((unit) => ({
            unitId: String(unit.unitId),
            conversionToBase: String(unit.conversionToBase),
            isInUse: unit.isInUse,
          })))
      })
      .catch((error: unknown) => {
        if (active) setFormError(getErrorMessage(error))
      })
      .finally(() => {
        if (active) setUnitsLoading(false)
      })

    return () => {
      active = false
    }
  }, [product])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setFormError(null)
    setValidationMessages([])

    const productSku = sku.trim()
    const name = productName.trim()
    const selectedCategory = Number(categoryId)
    const selectedUnit = Number(unitId)
    const selectedBrand = brandId === '' ? null : Number(brandId)
    const mappedUnitIds = [selectedUnit, ...conversionUnits.map((unit) => Number(unit.unitId))]
    const submittedConversions = conversionUnits.map((unit) => ({
      unitId: Number(unit.unitId),
      conversionToBase: Number(unit.conversionToBase),
      isBaseUnit: false,
    }))
    const productBarcode = barcode.trim() || null
    const productDescription = description.trim() || null
    const errors: string[] = []
    if (productSku.length === 0 || productSku.length > 40) errors.push('SKU phải có từ 1 đến 40 ký tự.')
    if (name.length === 0 || name.length > 180) errors.push('Tên sản phẩm phải có từ 1 đến 180 ký tự.')
    if (!Number.isInteger(selectedCategory) || selectedCategory < 1) errors.push('Vui lòng chọn danh mục hợp lệ.')
    if (!Number.isInteger(selectedUnit) || selectedUnit < 1) errors.push('Vui lòng chọn đơn vị tính hợp lệ.')
    if (mappedUnitIds.some((id) => !Number.isInteger(id) || id < 1)) {
      errors.push('Vui lòng chọn đơn vị cho tất cả các dòng quy đổi.')
    }
    if (new Set(mappedUnitIds).size !== mappedUnitIds.length) {
      errors.push('Mỗi đơn vị chỉ được khai báo một lần cho sản phẩm.')
    }
    if (submittedConversions.some((unit) =>
      !Number.isFinite(unit.conversionToBase)
      || unit.conversionToBase <= 0
      || Math.round(unit.conversionToBase * 1_000_000) !== unit.conversionToBase * 1_000_000)) {
      errors.push('Tỷ lệ quy đổi phải lớn hơn 0 và có tối đa 6 chữ số thập phân.')
    }
    if (selectedBrand !== null && (!Number.isInteger(selectedBrand) || selectedBrand < 1)) {
      errors.push('Thương hiệu không hợp lệ.')
    }
    if (productBarcode && productBarcode.length > 60) errors.push('Mã vạch không được vượt quá 60 ký tự.')
    if (productDescription && productDescription.length > 500) errors.push('Mô tả không được vượt quá 500 ký tự.')
    if (errors.length > 0) {
      setValidationMessages(errors)
      return
    }

    const payload = {
      sku: productSku,
      productName: name,
      categoryId: selectedCategory,
      unitId: selectedUnit,
      units: [
        { unitId: selectedUnit, conversionToBase: 1, isBaseUnit: true },
        ...submittedConversions,
      ],
      brandId: selectedBrand,
      barcode: productBarcode,
      description: productDescription,
    }
    setSaving(true)
    try {
      if (product) {
        const request: ProductUpdateRequest = { ...payload, isPerishable, isActive }
        await catalogApi.updateProduct(product.productId, request)
      } else {
        const request: ProductCreateRequest = { ...payload, isPerishable, isActive }
        await catalogApi.createProduct(request)
      }
      onSaved()
    } catch (error) {
      setFormError(getErrorMessage(error))
      if (error instanceof ApiError) {
        setValidationMessages(Object.values(error.validationErrors).flat())
      }
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal
      description="Tồn kho được chuẩn hóa theo đơn vị cơ sở; mỗi đơn vị đóng gói quy đổi trực tiếp về đơn vị này."
      onClose={onClose}
      title={product ? 'Cập nhật sản phẩm' : 'Thêm sản phẩm'}
      wide
    >
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {formError ? <ErrorBanner message={formError} /> : null}
        <ValidationSummary messages={validationMessages} />
        <div className="form-grid">
          <label className="form-field">
            <span>SKU <b>*</b></span>
            <input autoFocus maxLength={40} onChange={(event) => setSku(event.target.value)} required value={sku} />
          </label>
          <label className="form-field">
            <span>Tên sản phẩm <b>*</b></span>
            <input maxLength={180} onChange={(event) => setProductName(event.target.value)} required value={productName} />
          </label>
          <label className="form-field">
            <span>Danh mục <b>*</b></span>
            <select onChange={(event) => setCategoryId(event.target.value)} required value={categoryId}>
              <option value="">Chọn danh mục</option>
              {categories.map((category) => (
                <option key={category.categoryId} value={category.categoryId}>
                  {category.categoryCode} — {category.categoryName}
                </option>
              ))}
            </select>
          </label>
          <label className="form-field">
            <span>Đơn vị cơ sở <b>*</b></span>
            <select
              disabled={Boolean(product && !canChangeBaseUnit)}
              onChange={(event) => {
                if (event.target.value !== unitId) {
                  setConversionUnits([])
                }
                setUnitId(event.target.value)
              }}
              required
              value={unitId}
            >
              <option value="">Chọn đơn vị tính</option>
              {units
                .filter((unit) => unit.isActive || unit.unitId === product?.unitId)
                .map((unit) => (
                  <option key={unit.unitId} value={unit.unitId}>
                    {unit.unitCode} — {unit.unitName}
                  </option>
                ))}
            </select>
            {product && !canChangeBaseUnit
              ? <small>Không thể đổi đơn vị cơ sở sau khi sản phẩm đã có giao dịch hoặc lịch sử tồn kho.</small>
              : null}
            {product && canChangeBaseUnit
              ? <small>
                {product.unitId
                  ? 'Đổi đơn vị cơ sở sẽ xóa các tỷ lệ hiện tại; hãy khai báo lại trực tiếp theo đơn vị cơ sở mới.'
                  : 'Dữ liệu cũ không xác định được đơn vị cơ sở; hãy chọn đơn vị đúng và khai báo lại mọi tỷ lệ.'}
              </small>
              : null}
            {!product
              ? <small>Đổi đơn vị cơ sở sẽ xóa các tỷ lệ hiện tại để bạn khai báo lại trực tiếp theo đơn vị mới.</small>
              : null}
          </label>
          <label className="form-field">
            <span>Thương hiệu</span>
            <select onChange={(event) => setBrandId(event.target.value)} value={brandId}>
              <option value="">Không chọn</option>
              {brands.map((brand) => (
                <option key={brand.brandId} value={brand.brandId}>
                  {brand.brandName}
                </option>
              ))}
            </select>
          </label>
          <label className="form-field">
            <span>Mã vạch</span>
            <input maxLength={60} onChange={(event) => setBarcode(event.target.value)} value={barcode} />
          </label>
          <label className="form-field form-field-wide">
            <span>Mô tả</span>
            <textarea maxLength={500} onChange={(event) => setDescription(event.target.value)} rows={3} value={description} />
          </label>
        </div>
        <section className="form-field-wide">
          <div className="table-toolbar-copy">
            <strong>Đơn vị đóng gói và quy đổi</strong>
            <span>1 đơn vị đóng gói = tỷ lệ × đơn vị cơ sở</span>
          </div>
          {unitsLoading ? <p>Đang tải đơn vị quy đổi…</p> : null}
          <div className="receiving-putaway-list">
            <div className="receiving-putaway-card">
              <strong>
                {units.find((unit) => String(unit.unitId) === unitId)?.unitName ?? 'Đơn vị cơ sở'}
              </strong>
              <span>1 đơn vị cơ sở = 1 đơn vị cơ sở</span>
            </div>
            {conversionUnits.map((conversion, index) => {
              const selectedIds = new Set([
                unitId,
                ...conversionUnits.filter((_, itemIndex) => itemIndex !== index).map((item) => item.unitId),
              ])
              const conversionUnit = units.find((unit) => String(unit.unitId) === conversion.unitId)
              const baseUnit = units.find((unit) => String(unit.unitId) === unitId)
              return (
                <div className="receiving-putaway-card" key={`conversion-${index}`}>
                  <label className="form-field">
                    <span>Đơn vị đóng gói</span>
                    <select
                      disabled={conversion.isInUse}
                      onChange={(event) => setConversionUnits((current) => current.map((item, itemIndex) =>
                        itemIndex === index ? { ...item, unitId: event.target.value } : item))}
                      value={conversion.unitId}
                    >
                      <option value="">Chọn đơn vị</option>
                      {units.filter((unit) =>
                        (unit.isActive || String(unit.unitId) === conversion.unitId)
                        && (!selectedIds.has(String(unit.unitId)) || String(unit.unitId) === conversion.unitId))
                        .map((unit) => (
                          <option key={unit.unitId} value={unit.unitId}>
                            {unit.unitCode} — {unit.unitName}
                          </option>
                        ))}
                    </select>
                  </label>
                  <label className="form-field">
                    <span>Số {baseUnit?.unitName ?? 'đơn vị cơ sở'} trong 1 {conversionUnit?.unitName ?? 'đơn vị'}</span>
                    <input
                      max="999999999999.999999"
                      min="0.000001"
                      onChange={(event) => setConversionUnits((current) => current.map((item, itemIndex) =>
                        itemIndex === index ? { ...item, conversionToBase: event.target.value } : item))}
                      readOnly={conversion.isInUse}
                      step="0.000001"
                      type="number"
                      value={conversion.conversionToBase}
                    />
                  </label>
                  <span className="code-text">
                    1 {conversionUnit?.unitName ?? 'đơn vị'} = {conversion.conversionToBase || '…'} {baseUnit?.unitName ?? 'đơn vị cơ sở'}
                  </span>
                  <button
                    className="btn btn-small btn-danger-ghost"
                    disabled={conversion.isInUse}
                    onClick={() => setConversionUnits((current) => current.filter((_, itemIndex) => itemIndex !== index))}
                    type="button"
                  >
                    {conversion.isInUse ? 'Đang dùng trong lịch sử' : 'Xóa đơn vị'}
                  </button>
                </div>
              )
            })}
          </div>
          <button
            className="btn btn-secondary"
            disabled={unitsLoading || units.filter((unit) => unit.isActive).every((unit) =>
              unit.unitId === Number(unitId)
              || conversionUnits.some((conversion) => Number(conversion.unitId) === unit.unitId))}
            onClick={() => {
              const availableUnit = units.find((unit) => unit.isActive
                && unit.unitId !== Number(unitId)
                && !conversionUnits.some((conversion) => Number(conversion.unitId) === unit.unitId))
              if (availableUnit) {
                setConversionUnits((current) => [
                  ...current,
                  { unitId: String(availableUnit.unitId), conversionToBase: '', isInUse: false },
                ])
              }
            }}
            type="button"
          >
            + Thêm đơn vị đóng gói
          </button>
        </section>
        <div className="checkbox-row">
          <label className="checkbox-field">
            <input checked={isPerishable} onChange={(event) => setIsPerishable(event.target.checked)} type="checkbox" />
            <span>Hàng dễ hỏng</span>
          </label>
          <label className="checkbox-field">
            <input checked={isActive} onChange={(event) => setIsActive(event.target.checked)} type="checkbox" />
            <span>Đang hoạt động</span>
          </label>
        </div>
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">
            Hủy
          </button>
          <button className="btn btn-primary" disabled={saving || unitsLoading || Boolean(formError)} type="submit">
            {saving ? 'Đang lưu…' : 'Lưu sản phẩm'}
          </button>
        </div>
      </form>
    </Modal>
  )
}

function ProductsPage() {
  const query = useApiQuery<ProductResponse[]>(apiRoutes.products)
  const categoriesQuery = useApiQuery<CategoryResponse[]>(apiRoutes.categories)
  const brandsQuery = useApiQuery<BrandResponse[]>(apiRoutes.brands)
  const unitsQuery = useApiQuery<UnitResponse[]>(apiRoutes.units)
  const [search, setSearch] = useState('')
  const [categoryFilter, setCategoryFilter] = useState('all')
  const [statusFilter, setStatusFilter] = useState('all')
  const [dialogProduct, setDialogProduct] = useState<DialogProduct>(undefined)
  const [detailsProduct, setDetailsProduct] = useState<ProductResponse | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const products = query.data ?? EMPTY_PRODUCTS
  const categories = categoriesQuery.data ?? EMPTY_CATEGORIES
  const brands = brandsQuery.data ?? EMPTY_BRANDS
  const units = unitsQuery.data ?? EMPTY_UNITS
  const activeProductCount = products.filter((product) => product.isActive).length
  const perishableProductCount = products.filter((product) => product.isPerishable).length
  const productMetrics = [
    { label: 'Tổng sản phẩm', value: products.length, icon: 'product' as const, tone: 'blue' },
    { label: 'Đang kinh doanh', value: activeProductCount, icon: 'overview' as const, tone: 'teal' },
    { label: 'Hàng cần bảo quản', value: perishableProductCount, icon: 'inventory' as const, tone: 'amber' },
    { label: 'Danh mục liên kết', value: new Set(products.map((product) => product.categoryId)).size, icon: 'category' as const, tone: 'violet' },
  ]

  const filtered = useMemo(() => {
    const normalized = search.trim().toLocaleLowerCase('vi')
    return products.filter((product) => {
      const matchesSearch =
        normalized.length === 0
        || product.sku.toLocaleLowerCase('vi').includes(normalized)
        || product.productName.toLocaleLowerCase('vi').includes(normalized)
        || (product.barcode ?? '').toLocaleLowerCase('vi').includes(normalized)
      const matchesCategory = categoryFilter === 'all' || String(product.categoryId) === categoryFilter
      const matchesStatus =
        statusFilter === 'all'
        || (statusFilter === 'active' ? product.isActive : !product.isActive)
      return matchesSearch && matchesCategory && matchesStatus
    })
  }, [products, search, categoryFilter, statusFilter])

  async function deleteProduct(product: ProductResponse) {
    if (!window.confirm(`Xóa sản phẩm "${product.productName}" (${product.sku})?`)) return
    setActionError(null)
    setNotice(null)
    try {
      await catalogApi.deleteProduct(product.productId)
      setNotice('Đã xóa sản phẩm.')
      query.reload()
    } catch (error) {
      setActionError(getErrorMessage(error))
    }
  }

  function saved() {
    setDialogProduct(undefined)
    setNotice(dialogProduct ? 'Đã cập nhật sản phẩm.' : 'Đã thêm sản phẩm.')
    setActionError(null)
    query.reload()
  }

  const columns = [
    {
      key: 'product',
      title: 'Sản phẩm',
      render: (item: ProductResponse) => (
        <div className="product-cell">
          <span className="product-avatar">{item.productName.trim().charAt(0).toLocaleUpperCase('vi')}</span>
          <span>
            <strong className="table-primary">{item.productName}</strong>
            <small className="code-text">{item.sku}</small>
          </span>
        </div>
      ),
    },
    {
      key: 'category',
      title: 'Danh mục',
      render: (item: ProductResponse) =>
        categories.find((category) => category.categoryId === item.categoryId)?.categoryName ?? `#${item.categoryId}`,
    },
    {
      key: 'brand',
      title: 'Thương hiệu',
      render: (item: ProductResponse) =>
        brands.find((brand) => brand.brandId === item.brandId)?.brandName ?? '—',
    },
    {
      key: 'unit',
      title: 'Đơn vị cơ sở',
      render: (item: ProductResponse) =>
        units.find((unit) => unit.unitId === item.unitId)?.unitName ?? (item.unitId ? `#${item.unitId}` : '—'),
    },
    {
      key: 'perishable',
      title: 'Bảo quản',
      render: (item: ProductResponse) => (
        <span className={`simple-tag${item.isPerishable ? ' tag-warm' : ''}`}>
          {item.isPerishable ? 'Dễ hỏng' : 'Thông thường'}
        </span>
      ),
    },
    {
      key: 'status',
      title: 'Trạng thái',
      render: (item: ProductResponse) => <StatusBadge active={item.isActive} />,
    },
    {
      key: 'actions',
      title: 'Thao tác',
      align: 'right' as const,
      render: (item: ProductResponse) => (
        <div className="row-actions">
          <button className="btn btn-small btn-secondary" onClick={() => setDetailsProduct(item)} type="button">
            Chi tiết
          </button>
          <button className="btn btn-small btn-secondary" onClick={() => setDialogProduct(item)} type="button">
            Sửa
          </button>
          <button className="btn btn-small btn-danger-ghost" onClick={() => void deleteProduct(item)} type="button">
            Xóa
          </button>
        </div>
      ),
    },
  ]

  return (
    <div className="wms-page products-page">
      <PageHeading
        action={
          <button className="btn btn-primary" onClick={() => setDialogProduct(null)} type="button">
            <span className="button-plus">+</span> Thêm sản phẩm
          </button>
        }
        description="Tra cứu và quản lý thông tin sản phẩm trong danh mục WMS."
        title="Sản phẩm"
      />
      <section aria-label="Thống kê danh mục sản phẩm" className="products-overview">
        <div className="products-overview-copy">
          <span className="products-overview-icon"><Icon name="product" size={22} /></span>
          <span>
            <strong>Danh mục hàng hóa</strong>
            <small>Đơn vị cơ sở và quy cách đóng gói được quản lý theo từng SKU.</small>
          </span>
        </div>
        <div className="products-metrics">
          {productMetrics.map((metric) => (
            <div className={`products-metric products-metric-${metric.tone}`} key={metric.label}>
              <span className="products-metric-icon"><Icon name={metric.icon} size={16} /></span>
              <span><strong>{query.loading ? '…' : query.error ? '—' : metric.value.toLocaleString('vi-VN')}</strong><small>{metric.label}</small></span>
            </div>
          ))}
        </div>
      </section>
      {notice ? <NoticeBanner message={notice} onDismiss={() => setNotice(null)} /> : null}
      {actionError ? <ErrorBanner message={actionError} /> : null}
      {query.error ? <ErrorBanner message={query.error} onRetry={query.reload} /> : null}
      {categoriesQuery.error ? <ErrorBanner message={`Không tải được danh mục: ${categoriesQuery.error}`} onRetry={categoriesQuery.reload} /> : null}
      {brandsQuery.error ? <ErrorBanner message={`Không tải được thương hiệu: ${brandsQuery.error}`} onRetry={brandsQuery.reload} /> : null}
      {unitsQuery.error ? <ErrorBanner message={`Không tải được đơn vị tính: ${unitsQuery.error}`} onRetry={unitsQuery.reload} /> : null}
      <section className="panel data-panel">
        <div className="table-toolbar">
          <div className="table-toolbar-copy">
            <strong>Danh sách sản phẩm</strong>
            <span>{query.loading ? 'Đang đồng bộ…' : `${filtered.length} bản ghi`}</span>
          </div>
          <div className="table-filters">
            <label className="search-box">
              <span aria-hidden="true">⌕</span>
              <input
                aria-label="Tìm sản phẩm"
                onChange={(event) => setSearch(event.target.value)}
                placeholder="Tìm SKU, tên, mã vạch..."
                value={search}
              />
            </label>
            <select aria-label="Lọc danh mục" onChange={(event) => setCategoryFilter(event.target.value)} value={categoryFilter}>
              <option value="all">Tất cả danh mục</option>
              {categories.map((category) => (
                <option key={category.categoryId} value={category.categoryId}>
                  {category.categoryName}
                </option>
              ))}
            </select>
            <select aria-label="Lọc theo trạng thái" onChange={(event) => setStatusFilter(event.target.value)} value={statusFilter}>
              <option value="all">Tất cả trạng thái</option>
              <option value="active">Đang hoạt động</option>
              <option value="inactive">Ngừng hoạt động</option>
            </select>
          </div>
        </div>
        <DataTable
          columns={columns}
          emptyMessage={search ? 'Không tìm thấy sản phẩm phù hợp.' : 'Chưa có sản phẩm nào.'}
          getKey={(item) => item.productId}
          loading={query.loading}
          rows={filtered}
        />
      </section>
      {dialogProduct !== undefined ? (
        <ProductDialog
          brands={brands}
          categories={categories}
          units={units}
          key={dialogProduct?.productId ?? 'new'}
          onClose={() => setDialogProduct(undefined)}
          onSaved={saved}
          product={dialogProduct}
        />
      ) : null}
      {detailsProduct ? (
        <ProductDetailsDialog
          brands={brands}
          categories={categories}
          key={detailsProduct.productId}
          onClose={() => setDetailsProduct(null)}
          product={detailsProduct}
        />
      ) : null}
    </div>
  )
}

export default ProductsPage
