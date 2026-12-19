import { useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import {
  DataTable,
  ErrorBanner,
  Icon,
  Modal,
  NoticeBanner,
  PageHeading,
  ValidationSummary,
} from '../components/Ui'
import { PermissionButton } from '../components/PermissionButton'
import { useApiQuery } from '../hooks/useApiQuery'
import { ApiError, getErrorMessage } from '../services/apiClient'
import { apiRoutes } from '../services/catalogApi'
import { receivingApi, receivingRoutes } from '../services/receivingApi'
import { warehouseRoutes } from '../services/warehouseApi'
import type { AuthenticatedUserResponse } from './LoginPage'
import type {
  ConfirmGoodsReceiptRequest,
  CreatePurchaseOrderLineRequest,
  CreatePurchaseOrderRequest,
  CountryResponse,
  CurrencyResponse,
  GoodsReceiptCheckInLineRequest,
  GoodsReceiptListItemResponse,
  GoodsReceiptPutawayItemRequest,
  GoodsReceiptResponse,
  ManufacturerResponse,
  ProductResponse,
  ProductUnitOptionResponse,
  PurchaseOrderResponse,
  ReceivingBinOptionResponse,
  SaveQualityInspectionCheckRequest,
  SupplierResponse,
  WarehouseResponse,
} from '../types/contracts'

type ReceivingTab = 'receipts' | 'orders'

const EMPTY_ORDERS: PurchaseOrderResponse[] = []
const EMPTY_RECEIPTS: GoodsReceiptListItemResponse[] = []

function statusText(status: string) {
  const labels: Record<string, string> = {
    Draft: 'Nháp',
    Submitted: 'Chờ duyệt',
    Approved: 'Đã duyệt',
    PartiallyReceived: 'Nhận một phần',
    Received: 'Đã nhận đủ',
    Checking: 'Đang kiểm nhận',
    PendingApproval: 'Chờ quản lý duyệt',
    Returned: 'Cần xử lý lại',
    Accepted: 'Đã nhập kho',
    PartiallyAccepted: 'Nhập một phần',
    Rejected: 'Từ chối',
    Cancelled: 'Đã hủy',
    Passed: 'Đạt',
    Failed: 'Không đạt',
    Pending: 'Chờ kiểm tra',
    Conditional: 'Có điều kiện',
    GoodsReceiptCreated: 'Tạo phiếu nhập',
    GoodsReceiptCheckedIn: 'Cập nhật kiểm nhận',
    GoodsReceiptSubmitted: 'Gửi chờ duyệt',
    GoodsReceiptReturned: 'Trả phiếu',
    GoodsReceiptQualityInspected: 'Kiểm tra chất lượng',
    GoodsReceiptApproved: 'Duyệt nhập kho',
    GoodsReceiptFinalized: 'Hoàn tất nhập kho',
    GoodsReceiptCancelled: 'Hủy phiếu',
  }
  return labels[status] ?? status
}

function statusTone(status: string) {
  if (['Accepted', 'Approved', 'Passed', 'Pass'].includes(status)) return 'success'
  if (['PartiallyAccepted', 'Submitted', 'PendingApproval', 'Returned', 'PartiallyReceived', 'Pending', 'Conditional'].includes(status)) return 'warning'
  if (status === 'Checking') return 'progress'
  if (['Rejected', 'Failed', 'Fail', 'Cancelled'].includes(status)) return 'danger'
  return 'neutral'
}

function formatQuantity(value: number) {
  return new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 3 }).format(value)
}

function formatPrice(value: number, currencyCode: string) {
  return `${new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 4 }).format(value)} ${currencyCode}`
}

function formatDate(value: string) {
  return new Intl.DateTimeFormat('vi-VN', { dateStyle: 'medium' }).format(new Date(value))
}

interface PurchaseOrderLineEditorProps {
  index: number
  products: ProductResponse[]
  line: { productId: string; unitId: string; quantity: string; unitPrice: string }
  onChange: (index: number, line: PurchaseOrderLineEditorProps['line']) => void
  onRemove: (index: number) => void
  canRemove: boolean
}

function PurchaseOrderLineEditor({
  index,
  products,
  line,
  onChange,
  onRemove,
  canRemove,
}: PurchaseOrderLineEditorProps) {
  const productId = Number(line.productId)
  const unitsQuery = useApiQuery<ProductUnitOptionResponse[]>(
    productId > 0 ? receivingRoutes.productUnits(productId) : null,
  )
  const selectedUnit = unitsQuery.data?.find((unit) => unit.unitId === Number(line.unitId))
  const baseUnit = unitsQuery.data?.find((unit) => unit.isBaseUnit)

  return (
    <div className="receiving-order-line">
      <label className="form-field">
        <span>Sản phẩm <b>*</b></span>
        <select
          onChange={(event) => onChange(index, { ...line, productId: event.target.value, unitId: '' })}
          required
          value={line.productId}
        >
          <option value="">Chọn sản phẩm</option>
          {products.filter((product) => product.isActive).map((product) => (
            <option key={product.productId} value={product.productId}>{product.sku} — {product.productName}</option>
          ))}
        </select>
      </label>
      <label className="form-field">
        <span>Đơn vị <b>*</b></span>
        <select
          disabled={productId <= 0 || unitsQuery.loading}
          onChange={(event) => onChange(index, { ...line, unitId: event.target.value })}
          required
          value={line.unitId}
        >
          <option value="">{unitsQuery.loading ? 'Đang tải đơn vị…' : 'Chọn đơn vị'}</option>
          {(unitsQuery.data ?? []).map((unit) => (
            <option key={unit.unitId} value={unit.unitId}>{unit.unitCode} — {unit.unitName}</option>
          ))}
        </select>
        {selectedUnit && baseUnit ? (
          <small className="code-text">
            1 {selectedUnit.unitName} = {selectedUnit.conversionToBase} {baseUnit.unitName} trong tồn kho.
          </small>
        ) : null}
        {unitsQuery.error ? (
          <div className="receiving-lookup-error">
            <small className="field-error">{unitsQuery.error}</small>
            <button className="text-button" onClick={unitsQuery.reload} type="button">Thử tải lại</button>
          </div>
        ) : null}
      </label>
      <label className="form-field">
        <span>Số lượng đặt <b>*</b></span>
        <input
          min="0.001"
          onChange={(event) => onChange(index, { ...line, quantity: event.target.value })}
          required
          step="0.001"
          type="number"
          value={line.quantity}
        />
      </label>
      <label className="form-field">
        <span>Đơn giá <b>*</b></span>
        <input
          min="0"
          onChange={(event) => onChange(index, { ...line, unitPrice: event.target.value })}
          required
          step="0.0001"
          type="number"
          value={line.unitPrice}
        />
      </label>
      <button
        aria-label="Xóa dòng sản phẩm"
        className="btn btn-small btn-danger-ghost"
        disabled={!canRemove}
        onClick={() => onRemove(index)}
        type="button"
      >
        Xóa
      </button>
    </div>
  )
}

function CreatePurchaseOrderDialog({
  suppliers,
  products,
  currencies,
  onClose,
  onSaved,
}: {
  suppliers: SupplierResponse[]
  products: ProductResponse[]
  currencies: CurrencyResponse[]
  onClose: () => void
  onSaved: () => void
}) {
  const [supplierId, setSupplierId] = useState('')
  const [currencyId, setCurrencyId] = useState('')
  const [exchangeRate, setExchangeRate] = useState('')
  const [orderDate, setOrderDate] = useState('')
  const [expectedDate, setExpectedDate] = useState('')
  const [note, setNote] = useState('')
  const [lines, setLines] = useState([{ productId: '', unitId: '', quantity: '', unitPrice: '' }])
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [validationMessages, setValidationMessages] = useState<string[]>([])

  function updateLine(index: number, line: typeof lines[number]) {
    setLines((current) => current.map((item, itemIndex) => itemIndex === index ? line : item))
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setValidationMessages([])

    const requestLines: CreatePurchaseOrderLineRequest[] = lines.map((line) => ({
      productId: Number(line.productId),
      unitId: Number(line.unitId),
      orderedQuantity: Number(line.quantity),
      unitPrice: Number(line.unitPrice),
    }))
    const errors: string[] = []
    if (!Number.isInteger(Number(supplierId)) || Number(supplierId) < 1) errors.push('Chọn nhà cung cấp hợp lệ.')
    if (!Number.isInteger(Number(currencyId)) || Number(currencyId) < 1) errors.push('Chọn tiền tệ hợp lệ.')
    if (!Number.isFinite(Number(exchangeRate)) || Number(exchangeRate) <= 0) errors.push('Tỷ giá phải lớn hơn 0.')
    if (requestLines.some((line) =>
      !Number.isInteger(line.productId) || line.productId < 1
      || !Number.isInteger(line.unitId) || line.unitId < 1
      || !Number.isFinite(line.orderedQuantity) || line.orderedQuantity <= 0
      || !Number.isFinite(line.unitPrice) || line.unitPrice < 0)) {
      errors.push('Mỗi dòng cần có sản phẩm, đơn vị, số lượng dương và đơn giá hợp lệ.')
    }
    if (expectedDate && expectedDate < orderDate) errors.push('Ngày dự kiến không được trước ngày đặt.')
    if (lines.some((line) => !line.productId || !line.unitId || !line.quantity || !line.unitPrice)) {
      errors.push('Vui lòng hoàn tất đầy đủ các dòng sản phẩm.')
    }
    if (errors.length > 0) {
      setValidationMessages(errors)
      return
    }

    const request: CreatePurchaseOrderRequest = {
      supplierId: Number(supplierId),
      currencyId: Number(currencyId),
      exchangeRate: Number(exchangeRate),
      orderDate: new Date(`${orderDate}T00:00:00`).toISOString(),
      expectedDate: expectedDate || null,
      createdByEmployeeId: null,
      note: note.trim() || null,
      lines: requestLines,
    }

    setSaving(true)
    try {
      await receivingApi.createPurchaseOrder(request)
      onSaved()
    } catch (saveError) {
      setError(getErrorMessage(saveError))
      if (saveError instanceof ApiError) setValidationMessages(Object.values(saveError.validationErrors).flat())
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal
      description="Tạo đơn nháp từ nhà cung cấp, sản phẩm, đơn vị, tiền tệ và giá do người dùng cung cấp."
      onClose={onClose}
      title="Tạo đơn mua hàng"
      wide
    >
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        <ValidationSummary messages={validationMessages} />
        <div className="form-grid">
          <label className="form-field">
            <span>Nhà cung cấp <b>*</b></span>
            <select onChange={(event) => setSupplierId(event.target.value)} required value={supplierId}>
              <option value="">Chọn nhà cung cấp</option>
              {suppliers.filter((supplier) => supplier.isActive).map((supplier) => (
                <option key={supplier.supplierId} value={supplier.supplierId}>
                  {supplier.supplierCode} — {supplier.supplierName}
                </option>
              ))}
            </select>
          </label>
          <label className="form-field">
            <span>Tiền tệ <b>*</b></span>
            <select onChange={(event) => setCurrencyId(event.target.value)} required value={currencyId}>
              <option value="">Chọn tiền tệ</option>
              {currencies.filter((currency) => currency.isActive).map((currency) => (
                <option key={currency.currencyId} value={currency.currencyId}>
                  {currency.currencyCode} — {currency.currencyName}
                </option>
              ))}
            </select>
          </label>
          <label className="form-field">
            <span>Tỷ giá <b>*</b></span>
            <input
              min="0.000001"
              onChange={(event) => setExchangeRate(event.target.value)}
              required
              step="0.000001"
              type="number"
              value={exchangeRate}
            />
            <small>Nhập tỷ giá đã được thống nhất cho đơn này; hệ thống không tự suy đoán tỷ giá.</small>
          </label>
          <label className="form-field">
            <span>Ngày đặt <b>*</b></span>
            <input onChange={(event) => setOrderDate(event.target.value)} required type="date" value={orderDate} />
          </label>
          <label className="form-field">
            <span>Ngày dự kiến</span>
            <input onChange={(event) => setExpectedDate(event.target.value)} type="date" value={expectedDate} />
          </label>
          <label className="form-field">
            <span>Ghi chú</span>
            <input maxLength={500} onChange={(event) => setNote(event.target.value)} value={note} />
          </label>
        </div>
        <section className="receiving-lines">
          <div className="receiving-section-heading">
            <h3>Sản phẩm đặt mua</h3>
            <button
              className="btn btn-secondary btn-small"
              onClick={() => setLines((current) => [...current, { productId: '', unitId: '', quantity: '', unitPrice: '' }])}
              type="button"
            >
              + Thêm dòng
            </button>
          </div>
          {lines.map((line, index) => (
            <PurchaseOrderLineEditor
              canRemove={lines.length > 1}
              index={index}
              key={index}
              line={line}
              onChange={updateLine}
              onRemove={(removeIndex) => setLines((current) => current.filter((_, itemIndex) => itemIndex !== removeIndex))}
              products={products}
            />
          ))}
        </section>
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Hủy</button>
          <PermissionButton className="btn btn-primary" disabled={saving} permissionCode="receiving.create" type="submit">{saving ? 'Đang lưu…' : 'Tạo đơn nháp'}</PermissionButton>
        </div>
      </form>
    </Modal>
  )
}

function CreateReceiptDialog({
  orders,
  warehouses,
  onClose,
  onSaved,
}: {
  orders: PurchaseOrderResponse[]
  warehouses: WarehouseResponse[]
  onClose: () => void
  onSaved: () => void
}) {
  const eligibleOrders = orders.filter((order) => order.status === 'Approved' || order.status === 'PartiallyReceived')
  const activeWarehouses = warehouses.filter((warehouse) => warehouse.isActive)
  const [purchaseOrderId, setPurchaseOrderId] = useState('')
  const [warehouseId, setWarehouseId] = useState('')
  const [note, setNote] = useState('')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setSaving(true)
    try {
      await receivingApi.createReceipt({
        purchaseOrderId: Number(purchaseOrderId),
        warehouseId: Number(warehouseId),
        receivedByEmployeeId: null,
        note: note.trim() || null,
      })
      onSaved()
    } catch (saveError) {
      setError(getErrorMessage(saveError))
    } finally {
      setSaving(false)
    }
  }

  const selectedOrder = eligibleOrders.find((order) => order.purchaseOrderId === Number(purchaseOrderId))

  return (
    <Modal description="Phiếu nháp được tạo từ đơn mua đã duyệt; tồn kho chưa thay đổi." onClose={onClose} title="Tạo phiếu nhập">
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        {eligibleOrders.length === 0 ? (
          <div className="empty-state">
            <strong>Chưa có đơn mua đủ điều kiện</strong>
            <span>Tạo đơn mua, gửi duyệt và duyệt đơn trước khi nhận hàng.</span>
          </div>
        ) : activeWarehouses.length === 0 ? (
          <div className="empty-state">
            <strong>Chưa có kho đang hoạt động</strong>
            <span>Không thể tạo phiếu nhập cho đến khi API trả về ít nhất một kho hoạt động.</span>
          </div>
        ) : (
          <>
            <label className="form-field">
              <span>Đơn mua <b>*</b></span>
              <select onChange={(event) => setPurchaseOrderId(event.target.value)} required value={purchaseOrderId}>
                <option value="">Chọn đơn mua đã duyệt</option>
                {eligibleOrders.map((order) => (
                  <option key={order.purchaseOrderId} value={order.purchaseOrderId}>
                    {order.poNumber} — {order.supplierName} ({statusText(order.status)})
                  </option>
                ))}
              </select>
            </label>
            {selectedOrder ? (
              <section className="receiving-order-summary">
                <strong>{selectedOrder.supplierName} · {selectedOrder.currencyCode} · tỷ giá {selectedOrder.exchangeRate}</strong>
                {selectedOrder.lines.map((line) => (
                  <div key={line.purchaseOrderDetailId}>
                    <span>{line.sku} — {line.productName}</span>
                    <span>
                      Còn theo đơn: {formatQuantity(Math.max(0, line.orderedQuantity - line.previouslyAcceptedQuantity))} {line.unitCode}
                      {' · '}Đơn giá: {formatPrice(line.unitPrice, selectedOrder.currencyCode)}
                    </span>
                  </div>
                ))}
              </section>
            ) : null}
            <label className="form-field">
              <span>Kho nhận <b>*</b></span>
              <select onChange={(event) => setWarehouseId(event.target.value)} required value={warehouseId}>
                <option value="">Chọn kho</option>
                {activeWarehouses.map((warehouse) => (
                  <option key={warehouse.warehouseId} value={warehouse.warehouseId}>
                    {warehouse.warehouseCode} — {warehouse.warehouseName}
                  </option>
                ))}
              </select>
            </label>
            <label className="form-field">
              <span>Ghi chú</span>
              <textarea maxLength={500} onChange={(event) => setNote(event.target.value)} rows={2} value={note} />
            </label>
            <div className="modal-actions">
              <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Hủy</button>
              <PermissionButton className="btn btn-primary" disabled={saving || activeWarehouses.length === 0} permissionCode="receiving.create" type="submit">{saving ? 'Đang tạo…' : 'Tạo phiếu nháp'}</PermissionButton>
            </div>
          </>
        )}
      </form>
    </Modal>
  )
}

function CheckInDialog({
  receipt,
  onClose,
  onSaved,
}: {
  receipt: GoodsReceiptResponse
  onClose: () => void
  onSaved: () => void
}) {
  const [quantities, setQuantities] = useState(() => Object.fromEntries(
    receipt.lines.map((line) => [line.goodsReceiptDetailId, {
      received: String(line.receivedQuantity),
      accepted: String(line.acceptedQuantity),
      rejected: String(line.rejectedQuantity),
    }]),
  ))
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    const lines: GoodsReceiptCheckInLineRequest[] = receipt.lines.map((line) => ({
      goodsReceiptDetailId: line.goodsReceiptDetailId,
      receivedQuantity: Number(quantities[line.goodsReceiptDetailId]?.received ?? 0),
      acceptedQuantity: Number(quantities[line.goodsReceiptDetailId]?.accepted ?? 0),
      rejectedQuantity: Number(quantities[line.goodsReceiptDetailId]?.rejected ?? 0),
    }))
    if (lines.some((line) =>
      !Number.isFinite(line.receivedQuantity)
      || !Number.isFinite(line.acceptedQuantity)
      || !Number.isFinite(line.rejectedQuantity)
      || line.receivedQuantity < 0
      || line.acceptedQuantity < 0
      || line.rejectedQuantity < 0
      || line.acceptedQuantity + line.rejectedQuantity > line.receivedQuantity)) {
      setError('Số lượng phải không âm; chấp nhận cộng từ chối không được vượt quá số thực nhận.')
      return
    }

    setSaving(true)
    try {
      await receivingApi.saveCheckIn(receipt.goodsReceiptId, { lines })
      onSaved()
    } catch (saveError) {
      setError(getErrorMessage(saveError))
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal description="Ghi nhận số thực nhận và phân loại đạt/từ chối; chưa cập nhật tồn kho." onClose={onClose} title="Kiểm nhận hàng" wide>
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        <div className="table-scroll">
          <table className="data-table">
            <thead><tr><th>Sản phẩm</th><th>Đặt</th><th>Thực nhận</th><th>Chấp nhận</th><th>Từ chối</th><th>Chờ xử lý</th></tr></thead>
            <tbody>
              {receipt.lines.map((line) => {
                const values = quantities[line.goodsReceiptDetailId]
                return (
                  <tr key={line.goodsReceiptDetailId}>
                    <td>{line.sku} — {line.productName}</td>
                    <td>{formatQuantity(line.orderedQuantity)} {line.unitCode}</td>
                    {(['received', 'accepted', 'rejected'] as const).map((key) => (
                      <td key={key}>
                        <input
                          aria-label={`${key} ${line.sku}`}
                          min="0"
                          onChange={(event) => setQuantities((current) => ({
                            ...current,
                            [line.goodsReceiptDetailId]: {
                              ...current[line.goodsReceiptDetailId],
                              [key]: event.target.value,
                            },
                          }))}
                          step="0.001"
                          type="number"
                          value={values[key]}
                        />
                      </td>
                    ))}
                    <td>
                      {formatQuantity(
                        Number(values.received) - Number(values.accepted) - Number(values.rejected),
                      )} {line.unitCode}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
        <p className="form-help">Phần thực nhận chưa phân loại được tính là hàng chờ xử lý. Phải phân loại hết và có QC phù hợp trước khi xác nhận nhập kho.</p>
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Hủy</button>
          <PermissionButton className="btn btn-primary" disabled={saving} permissionCode="receiving.check-in" type="submit">{saving ? 'Đang lưu…' : 'Lưu kiểm nhận'}</PermissionButton>
        </div>
      </form>
    </Modal>
  )
}

function QualityInspectionDialog({
  receipt,
  onClose,
  onSaved,
}: {
  receipt: GoodsReceiptResponse
  onClose: () => void
  onSaved: () => void
}) {
  const [checks, setChecks] = useState<SaveQualityInspectionCheckRequest[]>(() =>
    receipt.lines.filter((line) => line.receivedQuantity > 0).map((line) => {
      const current = receipt.qualityInspection?.checks.find(
        (check) => check.goodsReceiptDetailId === line.goodsReceiptDetailId,
      )
      return {
        goodsReceiptDetailId: line.goodsReceiptDetailId,
        checkName: current?.checkName ?? '',
        result: (current?.result as SaveQualityInspectionCheckRequest['result'] | undefined) ?? 'Pending',
        note: current?.note ?? null,
      }
    }),
  )
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    if (checks.some((check) => !check.checkName.trim())) {
      setError('Nhập tên nội dung kiểm tra cho từng dòng nhận.')
      return
    }
    setSaving(true)
    try {
      await receivingApi.saveQualityInspection(receipt.goodsReceiptId, {
        inspectorEmployeeId: null,
        note: null,
        checks: checks.map((check) => ({ ...check, checkName: check.checkName.trim() })),
      })
      onSaved()
    } catch (saveError) {
      setError(getErrorMessage(saveError))
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal description="Mỗi lần kiểm tra được lưu thành lịch sử riêng. Lượng chấp nhận chỉ vào tồn khi các kiểm tra của dòng đó đều đạt." onClose={onClose} title="Kiểm tra chất lượng" wide>
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        {checks.length === 0 ? <ErrorBanner message="Chưa có dòng thực nhận để kiểm tra chất lượng." /> : null}
        <div className="table-scroll">
          <table className="data-table">
            <thead><tr><th>Sản phẩm</th><th>Nội dung kiểm tra</th><th>Kết quả</th></tr></thead>
            <tbody>
              {checks.map((check, index) => {
                const line = receipt.lines.find((item) => item.goodsReceiptDetailId === check.goodsReceiptDetailId)
                return (
                  <tr key={check.goodsReceiptDetailId}>
                    <td>{line?.sku} — {line?.productName}</td>
                    <td>
                      <input
                        aria-label={`Nội dung kiểm tra ${line?.sku ?? ''}`}
                        maxLength={120}
                        onChange={(event) => setChecks((current) =>
                          current.map((item, itemIndex) => itemIndex === index
                            ? { ...item, checkName: event.target.value }
                            : item))}
                        required
                        value={check.checkName}
                      />
                    </td>
                    <td>
                      <select
                        aria-label={`Kết quả kiểm tra ${line?.sku ?? ''}`}
                        className={`receiving-qc-select receiving-qc-select--${statusTone(check.result)}`}
                        onChange={(event) => setChecks((current) =>
                          current.map((item, itemIndex) => itemIndex === index
                            ? { ...item, result: event.target.value as SaveQualityInspectionCheckRequest['result'] }
                            : item))}
                        value={check.result}
                      >
                        <option value="Pending">Chờ kiểm tra</option>
                        <option value="Pass">Đạt</option>
                        <option value="Fail">Không đạt</option>
                        <option value="NotApplicable">Không áp dụng</option>
                      </select>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Hủy</button>
          <PermissionButton className="btn btn-primary" disabled={saving || checks.length === 0} permissionCode="receiving.quality-inspection" type="submit">
            {saving ? 'Đang lưu…' : 'Lưu kết quả'}
          </PermissionButton>
        </div>
      </form>
    </Modal>
  )
}

function ConfirmReceiptDialog({
  receipt,
  manufacturers,
  countries,
  onClose,
  onSaved,
}: {
  receipt: GoodsReceiptResponse
  manufacturers: ManufacturerResponse[]
  countries: CountryResponse[]
  onClose: () => void
  onSaved: () => void
}) {
  const binsQuery = useApiQuery<ReceivingBinOptionResponse[]>(
    receivingRoutes.warehouseBins(receipt.warehouseId),
  )
  const acceptedLines = receipt.lines.filter((line) => line.acceptedQuantity > 0)
  type PutawayAllocationDraft = {
    lotCode: string
    manufacturerId: string
    countryId: string
    binId: string
    quantity: string
    manufactureDate: string
    expiryDate: string
    supplierLotCode: string
  }
  const [putaway, setPutaway] = useState<Record<number, PutawayAllocationDraft[]>>(() =>
    Object.fromEntries(acceptedLines.map((line) => [line.goodsReceiptDetailId, [{
      lotCode: '',
      manufacturerId: '',
      countryId: '',
      binId: '',
      quantity: String(line.acceptedQuantity),
      manufactureDate: '',
      expiryDate: '',
      supplierLotCode: '',
    }]])),
  )
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  function update(
    detailId: number,
    index: number,
    field: keyof PutawayAllocationDraft,
    value: string,
  ) {
    setPutaway((current) => ({
      ...current,
      [detailId]: (current[detailId] ?? []).map((item, itemIndex) =>
        itemIndex === index ? { ...item, [field]: value } : item),
    }))
  }

  function addAllocation(detailId: number) {
    setPutaway((current) => ({
      ...current,
      [detailId]: [
        ...(current[detailId] ?? []),
        {
          lotCode: '',
          manufacturerId: '',
          countryId: '',
          binId: '',
          quantity: '0',
          manufactureDate: '',
          expiryDate: '',
          supplierLotCode: '',
        },
      ],
    }))
  }

  function removeAllocation(detailId: number, index: number) {
    setPutaway((current) => ({
      ...current,
      [detailId]: (current[detailId] ?? []).filter((_, itemIndex) => itemIndex !== index),
    }))
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    const items: GoodsReceiptPutawayItemRequest[] = acceptedLines.flatMap((line) =>
      (putaway[line.goodsReceiptDetailId] ?? []).map((item) => ({
        goodsReceiptDetailId: line.goodsReceiptDetailId,
        quantity: Number(item.quantity),
        lotCode: item.lotCode.trim(),
        manufacturerId: Number(item.manufacturerId),
        countryId: Number(item.countryId),
        binId: Number(item.binId),
        manufactureDate: item.manufactureDate || null,
        expiryDate: item.expiryDate || null,
        supplierLotCode: item.supplierLotCode.trim() || null,
      })))
    if (items.some((item) =>
      !Number.isFinite(item.quantity)
      || item.quantity <= 0
      || Math.round(item.quantity * 1000) !== item.quantity * 1000
      || !item.lotCode
      || item.manufacturerId < 1
      || item.countryId < 1
      || item.binId < 1)) {
      setError('Mỗi phân bổ cần số lượng hợp lệ, mã lô, nhà sản xuất, xuất xứ và vị trí lưu trữ.')
      return
    }

    if (acceptedLines.some((line) =>
      items.filter((item) => item.goodsReceiptDetailId === line.goodsReceiptDetailId)
        .reduce((sum, item) => sum + item.quantity, 0) !== line.acceptedQuantity)) {
      setError('Tổng put-away theo từng dòng phải bằng chính xác số lượng được chấp nhận.')
      return
    }

    setSaving(true)
    try {
      const request: ConfirmGoodsReceiptRequest = { putaway: items }
      await receivingApi.confirmReceipt(receipt.goodsReceiptId, request)
      onSaved()
    } catch (saveError) {
      setError(getErrorMessage(saveError))
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal
      description="Xác nhận sẽ tạo lô, số dư và giao dịch nhập kho trong một transaction. Số lượng tồn dùng đơn vị cơ sở."
      onClose={onClose}
      title="Xác nhận nhập kho"
      wide
    >
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        {binsQuery.error ? <ErrorBanner message={binsQuery.error} onRetry={binsQuery.reload} /> : null}
        {!binsQuery.loading && !binsQuery.error && (binsQuery.data?.length ?? 0) === 0 ? (
          <div className="alert alert-info">Kho này chưa có vị trí đang hoạt động để put-away.</div>
        ) : null}
        {acceptedLines.length > 0 && manufacturers.filter((manufacturer) => manufacturer.isActive).length === 0 ? (
          <div className="alert alert-info">Chưa có nhà sản xuất hoạt động để ghi nhận lô hàng.</div>
        ) : null}
        {acceptedLines.length > 0 && countries.filter((country) => country.isActive).length === 0 ? (
          <div className="alert alert-info">Chưa có quốc gia hoạt động để ghi nhận xuất xứ lô hàng.</div>
        ) : null}
        <div className="receiving-putaway-list">
          {acceptedLines.map((line) => {
            const allocations = putaway[line.goodsReceiptDetailId] ?? []
            const allocated = allocations.reduce((sum, item) => sum + (Number(item.quantity) || 0), 0)
            return (
              <section className="receiving-putaway-card" key={line.goodsReceiptDetailId}>
                <strong>{line.sku} — {line.productName}</strong>
                <span>Chấp nhận: {formatQuantity(line.acceptedQuantity)} {line.unitCode} · Đã phân bổ: {formatQuantity(allocated)} {line.unitCode}</span>
                {allocations.map((values, index) => (
                  <div className="receiving-putaway-card" key={`${line.goodsReceiptDetailId}-${index}`}>
                    <strong>Phân bổ {index + 1}</strong>
                    <div className="form-grid">
                      <label className="form-field">
                        <span>Số lượng ({line.unitCode}) <b>*</b></span>
                        <input
                          aria-label={`Số lượng put-away ${line.sku} ${index + 1}`}
                          min="0.001"
                          onChange={(event) => update(line.goodsReceiptDetailId, index, 'quantity', event.target.value)}
                          required
                          step="0.001"
                          type="number"
                          value={values.quantity}
                        />
                      </label>
                      <label className="form-field">
                        <span>Mã lô <b>*</b></span>
                        <input maxLength={60} onChange={(event) => update(line.goodsReceiptDetailId, index, 'lotCode', event.target.value)} required value={values.lotCode} />
                      </label>
                      <label className="form-field">
                        <span>Vị trí <b>*</b></span>
                        <select
                          onChange={(event) => update(line.goodsReceiptDetailId, index, 'binId', event.target.value)}
                          required
                          value={values.binId}
                        >
                          <option value="">{binsQuery.loading ? 'Đang tải vị trí…' : 'Chọn vị trí'}</option>
                          {(binsQuery.data ?? []).map((bin) => (
                            <option key={bin.binId} value={bin.binId}>
                              {bin.warehouseCode}/{bin.zoneCode}/{bin.aisleCode}/{bin.rackCode}/{bin.shelfCode}/{bin.binCode}
                            </option>
                          ))}
                        </select>
                      </label>
                      <label className="form-field">
                        <span>Nhà sản xuất <b>*</b></span>
                        <select
                          onChange={(event) => update(line.goodsReceiptDetailId, index, 'manufacturerId', event.target.value)}
                          required
                          value={values.manufacturerId}
                        >
                          <option value="">Chọn nhà sản xuất</option>
                          {manufacturers.filter((manufacturer) => manufacturer.isActive).map((manufacturer) => (
                            <option key={manufacturer.manufacturerId} value={manufacturer.manufacturerId}>{manufacturer.manufacturerName}</option>
                          ))}
                        </select>
                      </label>
                      <label className="form-field">
                        <span>Quốc gia xuất xứ <b>*</b></span>
                        <select
                          onChange={(event) => update(line.goodsReceiptDetailId, index, 'countryId', event.target.value)}
                          required
                          value={values.countryId}
                        >
                          <option value="">Chọn quốc gia</option>
                          {countries.filter((country) => country.isActive).map((country) => (
                            <option key={country.countryId} value={country.countryId}>{country.countryCode} — {country.countryName}</option>
                          ))}
                        </select>
                      </label>
                      <label className="form-field">
                        <span>Mã lô nhà cung cấp</span>
                        <input maxLength={60} onChange={(event) => update(line.goodsReceiptDetailId, index, 'supplierLotCode', event.target.value)} value={values.supplierLotCode} />
                      </label>
                      <label className="form-field">
                        <span>Ngày sản xuất</span>
                        <input onChange={(event) => update(line.goodsReceiptDetailId, index, 'manufactureDate', event.target.value)} type="date" value={values.manufactureDate} />
                      </label>
                      <label className="form-field">
                        <span>Hạn sử dụng</span>
                        <input onChange={(event) => update(line.goodsReceiptDetailId, index, 'expiryDate', event.target.value)} type="date" value={values.expiryDate} />
                      </label>
                      {allocations.length > 1 ? (
                        <button className="btn btn-danger-ghost" onClick={() => removeAllocation(line.goodsReceiptDetailId, index)} type="button">Xóa phân bổ</button>
                      ) : null}
                    </div>
                  </div>
                ))}
                <button className="btn btn-secondary btn-small" onClick={() => addAllocation(line.goodsReceiptDetailId)} type="button">
                  + Thêm lô / vị trí
                </button>
              </section>
            )
          })}
        </div>
        {acceptedLines.length === 0 ? <p>Không có số lượng được chấp nhận để nhập vào tồn kho.</p> : null}
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Hủy</button>
          <PermissionButton
            className="btn btn-primary"
            permissionCode="receiving.confirm"
            disabled={
              saving
              || binsQuery.loading
              || binsQuery.error !== null
              || (binsQuery.data?.length ?? 0) === 0
              || manufacturers.filter((manufacturer) => manufacturer.isActive).length === 0
              || countries.filter((country) => country.isActive).length === 0
              || acceptedLines.length === 0
            }
            type="submit"
          >
            {saving ? 'Đang xác nhận…' : 'Xác nhận và cập nhật tồn'}
          </PermissionButton>
        </div>
      </form>
    </Modal>
  )
}

function ReceiptDetailDialog({
  receipt,
  manufacturers,
  countries,
  allowEdit,
  allowReview,
  allowQualityControl,
  onClose,
  onChanged,
}: {
  receipt: GoodsReceiptResponse
  manufacturers: ManufacturerResponse[]
  countries: CountryResponse[]
  allowEdit: boolean
  allowReview: boolean
  allowQualityControl: boolean
  onClose: () => void
  onChanged: () => void
}) {
  const [dialog, setDialog] = useState<'checkin' | 'quality' | 'confirm' | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [returnReason, setReturnReason] = useState('')
  const [showReturnForm, setShowReturnForm] = useState(false)
  const canEdit = allowEdit && ['Draft', 'Returned', 'Checking'].includes(receipt.status)
  const canSubmit = canEdit
    && ['Draft', 'Returned'].includes(receipt.status)
    && receipt.lines.some((line) => line.receivedQuantity > 0)
    && receipt.lines.every((line) =>
      line.receivedQuantity === line.acceptedQuantity + line.rejectedQuantity)
  const canReviewPending = allowReview && receipt.status === 'PendingApproval'
  const canInspect = (allowReview || allowQualityControl)
    && ['PendingApproval', 'Checking'].includes(receipt.status)
  const hasInspection = receipt.qualityInspection !== null

  async function submitForApproval() {
    if (!window.confirm(`Gửi phiếu ${receipt.receiptNumber} sang quản lý duyệt?`)) return
    setError(null)
    try {
      await receivingApi.submitReceipt(receipt.goodsReceiptId)
      onChanged()
      onClose()
    } catch (submitError) {
      setError(getErrorMessage(submitError))
    }
  }

  async function returnForCorrection(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    try {
      await receivingApi.returnReceipt(receipt.goodsReceiptId, returnReason.trim())
      onChanged()
      onClose()
    } catch (returnError) {
      setError(getErrorMessage(returnError))
    }
  }

  async function cancelReceipt() {
    if (!window.confirm(`Hủy phiếu nhập ${receipt.receiptNumber}?`)) return
    setError(null)
    try {
      await receivingApi.cancelReceipt(receipt.goodsReceiptId)
      onChanged()
      onClose()
    } catch (cancelError) {
      setError(getErrorMessage(cancelError))
    }
  }

  return (
    <>
      <Modal
        className="receiving-detail-dialog"
        description={`${receipt.receiptNumber} · Đơn mua ${receipt.poNumber}`}
        onClose={onClose}
        title="Chi tiết phiếu nhập"
        wide
      >
        {error ? <ErrorBanner message={error} /> : null}
        <section className="receiving-detail-section">
          <div className="receiving-detail-section-heading"><h3>Thông tin phiếu</h3></div>
          <dl className="detail-list receiving-detail">
            <div><dt>Nhà cung cấp</dt><dd>{receipt.supplierName}</dd></div>
            <div><dt>Kho nhận</dt><dd>{receipt.warehouseCode} — {receipt.warehouseName}</dd></div>
            <div><dt>Ngày tạo phiếu</dt><dd>{formatDate(receipt.receivedAt)}</dd></div>
            <div>
              <dt>Trạng thái</dt>
              <dd><span className={`receiving-status receiving-status--${statusTone(receipt.status)}`}>{statusText(receipt.status)}</span></dd>
            </div>
          </dl>
        </section>
        <section className="receiving-detail-section">
          <div className="receiving-detail-section-heading">
            <h3>Sản phẩm và số lượng</h3>
            <span>{receipt.lines.length} dòng hàng</span>
          </div>
          <div className="table-scroll">
            <table className="data-table">
              <thead><tr><th>Sản phẩm</th><th>Đơn giá</th><th>Đặt</th><th>Đã nhận</th><th>Chấp nhận</th><th>Từ chối</th><th>Chờ xử lý</th></tr></thead>
              <tbody>
                {receipt.lines.map((line) => (
                  <tr key={line.goodsReceiptDetailId}>
                    <td>{line.sku} — {line.productName}</td>
                    <td>{formatPrice(line.unitPrice, receipt.currencyCode)}</td>
                    <td>{formatQuantity(line.orderedQuantity)} {line.unitCode}</td>
                    <td>{formatQuantity(line.receivedQuantity)} {line.unitCode}</td>
                    <td>{formatQuantity(line.acceptedQuantity)} {line.unitCode}</td>
                    <td>{formatQuantity(line.rejectedQuantity)} {line.unitCode}</td>
                    <td>{formatQuantity(line.heldQuantity)} {line.unitCode}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
        <section className="receiving-inspection">
          <div className="receiving-detail-section-heading">
            <h3>Lịch sử kiểm tra chất lượng</h3>
            <span>{receipt.inspectionHistory.length} lần kiểm tra</span>
          </div>
          {receipt.inspectionHistory.length > 0 ? (
            <>
              {receipt.inspectionHistory.map((inspection) => (
                <div className="receiving-inspection-record" key={inspection.qualityInspectionId}>
                  <p>
                    <strong>{inspection.inspectionNumber}</strong>
                    {' · '}
                    <span className={`receiving-status receiving-status--${statusTone(inspection.result)}`}>
                      {statusText(inspection.result)}
                    </span>
                    {' · '}{new Date(inspection.inspectedAt).toLocaleString('vi-VN')}
                  </p>
                  <ul>
                    {inspection.checks.map((check) => (
                      <li key={check.qualityInspectionDetailId}>
                        {check.checkName}:{' '}
                        <span className={`receiving-status receiving-status--${statusTone(check.result)}`}>
                          {statusText(check.result)}
                        </span>
                        {check.note ? ` — ${check.note}` : ''}
                      </li>
                    ))}
                  </ul>
                </div>
              ))}
            </>
          ) : <p>Chưa có kết quả kiểm tra.</p>}
        </section>
        <section className="receiving-inspection">
          <div className="receiving-detail-section-heading">
            <h3>Lịch sử phiếu</h3>
            <span>{receipt.statusHistory.length} sự kiện</span>
          </div>
          {receipt.statusHistory.length > 0 ? (
            <ol className="receiving-status-history">
              {receipt.statusHistory.map((entry) => (
                <li key={entry.auditLogId}>
                  <strong>{statusText(entry.status ?? entry.actionName)}</strong>
                  <span>{entry.actorName ?? entry.employeeId ?? 'Hệ thống'} · {new Date(entry.occurredAt).toLocaleString('vi-VN')}</span>
                  {entry.reason ? <small>Lý do trả phiếu: {entry.reason}</small> : null}
                </li>
              ))}
            </ol>
          ) : <p>Chưa có lịch sử trạng thái.</p>}
        </section>
        <div className="modal-actions">
          {canEdit ? (
            <>
              <PermissionButton className="btn btn-secondary" onClick={() => setDialog('checkin')} permissionCode="receiving.check-in" type="button">Kiểm nhận</PermissionButton>
              {canSubmit ? (
                <PermissionButton className="btn btn-primary" onClick={() => void submitForApproval()} permissionCode="receiving.submit" type="button">Gửi chờ duyệt</PermissionButton>
              ) : null}
              {allowReview && ['Draft', 'Returned'].includes(receipt.status) ? (
                <PermissionButton className="btn btn-danger-ghost" onClick={() => void cancelReceipt()} permissionCode="receiving.cancel" type="button">Hủy phiếu</PermissionButton>
              ) : null}
            </>
          ) : null}
          {canInspect ? (
            <>
              <PermissionButton className="btn btn-secondary" onClick={() => setDialog('quality')} permissionCode="receiving.quality-inspection" type="button">
                {hasInspection ? 'Cập nhật kiểm tra' : 'Kiểm tra chất lượng'}
              </PermissionButton>
              {canReviewPending && hasInspection && ['Passed', 'Failed'].includes(receipt.qualityInspection?.result ?? '') ? (
                <PermissionButton className="btn btn-primary" onClick={() => setDialog('confirm')} permissionCode="receiving.confirm" type="button">Duyệt & ghi tồn</PermissionButton>
              ) : null}
              {canReviewPending ? (
                <PermissionButton className="btn btn-danger-ghost" onClick={() => setShowReturnForm((current) => !current)} permissionCode="receiving.reject" type="button">
                  Trả phiếu
                </PermissionButton>
              ) : null}
            </>
          ) : null}
          <button className="btn btn-secondary" onClick={onClose} type="button">Đóng</button>
        </div>
        {showReturnForm ? (
          <form className="form-stack" onSubmit={(event) => void returnForCorrection(event)}>
            <label className="form-field">
              <span>Lý do trả phiếu <b>*</b></span>
              <textarea maxLength={500} minLength={1} onChange={(event) => setReturnReason(event.target.value)} required rows={3} value={returnReason} />
            </label>
            <PermissionButton className="btn btn-danger-ghost" disabled={!returnReason.trim()} permissionCode="receiving.reject" type="submit">Xác nhận trả phiếu</PermissionButton>
          </form>
        ) : null}
      </Modal>
      {dialog === 'checkin' ? (
        <CheckInDialog
          onClose={() => setDialog(null)}
          onSaved={() => {
            setDialog(null)
            onChanged()
          }}
          receipt={receipt}
        />
      ) : null}
      {dialog === 'quality' ? (
        <QualityInspectionDialog
          onClose={() => setDialog(null)}
          onSaved={() => {
            setDialog(null)
            onChanged()
          }}
          receipt={receipt}
        />
      ) : null}
      {dialog === 'confirm' ? (
        <ConfirmReceiptDialog
          countries={countries}
          manufacturers={manufacturers}
          onClose={() => setDialog(null)}
          onSaved={() => {
            setDialog(null)
            onChanged()
          }}
          receipt={receipt}
        />
      ) : null}
    </>
  )
}

function ReceivingPage({ user }: { user: AuthenticatedUserResponse }) {
  const isAdmin = user.roles.includes('Admin')
  const hasStaffScope = user.warehouseScopes.some((scope) => scope.assignmentRole === 'Staff')
  const ordersQuery = useApiQuery<PurchaseOrderResponse[]>(
    isAdmin || hasStaffScope ? receivingRoutes.purchaseOrders : null,
  )
  const suppliersQuery = useApiQuery<SupplierResponse[]>(apiRoutes.suppliers)
  const productsQuery = useApiQuery<ProductResponse[]>(apiRoutes.products)
  const currenciesQuery = useApiQuery<CurrencyResponse[]>(apiRoutes.currencies)
  const warehousesQuery = useApiQuery<WarehouseResponse[]>(warehouseRoutes.warehouses)
  const countriesQuery = useApiQuery<CountryResponse[]>(apiRoutes.countries)
  const manufacturersQuery = useApiQuery<ManufacturerResponse[]>(apiRoutes.manufacturers)
  const [tab, setTab] = useState<ReceivingTab>('receipts')
  const [search, setSearch] = useState('')
  const [receiptStatus, setReceiptStatus] = useState('')
  const [receiptSupplierId, setReceiptSupplierId] = useState('')
  const [receiptWarehouseId, setReceiptWarehouseId] = useState('')
  const [receiptFromDate, setReceiptFromDate] = useState('')
  const [receiptToDate, setReceiptToDate] = useState('')
  const [createOrder, setCreateOrder] = useState(false)
  const [createReceipt, setCreateReceipt] = useState(false)
  const [selectedReceiptId, setSelectedReceiptId] = useState<number | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const receiptListPath = useMemo(
    () => receiptFromDate && receiptToDate && receiptFromDate > receiptToDate
      ? null
      : receivingRoutes.receiptList({
        search: search.trim() || undefined,
        status: receiptStatus || undefined,
        supplierId: receiptSupplierId ? Number(receiptSupplierId) : undefined,
        warehouseId: receiptWarehouseId ? Number(receiptWarehouseId) : undefined,
        fromDate: receiptFromDate || undefined,
        toDate: receiptToDate || undefined,
      }),
    [receiptFromDate, receiptStatus, receiptSupplierId, receiptToDate, receiptWarehouseId, search],
  )
  const receiptsQuery = useApiQuery<GoodsReceiptListItemResponse[]>(receiptListPath)
  const orderQuery = useApiQuery<GoodsReceiptResponse>(
    selectedReceiptId ? receivingRoutes.receipt(selectedReceiptId) : null,
  )

  const orders = ordersQuery.data ?? EMPTY_ORDERS
  const receipts = receiptsQuery.data ?? EMPTY_RECEIPTS
  const filteredOrders = useMemo(() => {
    const normalized = search.trim().toLocaleLowerCase('vi')
    return orders.filter((order) =>
      normalized.length === 0
      || order.poNumber.toLocaleLowerCase('vi').includes(normalized)
      || order.supplierName.toLocaleLowerCase('vi').includes(normalized))
  }, [orders, search])
  const filteredReceipts = useMemo(() => {
    const normalized = search.trim().toLocaleLowerCase('vi')
    return receipts.filter((receipt) =>
      normalized.length === 0
      || receipt.receiptNumber.toLocaleLowerCase('vi').includes(normalized)
      || receipt.poNumber.toLocaleLowerCase('vi').includes(normalized)
      || receipt.supplierName.toLocaleLowerCase('vi').includes(normalized))
  }, [receipts, search])
  const eligibleOrderCount = orders.filter((order) => order.status === 'Approved' || order.status === 'PartiallyReceived').length
  const activeSuppliers = (suppliersQuery.data ?? []).filter((supplier) => supplier.isActive)
  const activeProducts = (productsQuery.data ?? []).filter((product) => product.isActive)
  const activeCurrencies = (currenciesQuery.data ?? []).filter((currency) => currency.isActive)
  const scopedWarehouses = (warehousesQuery.data ?? []).filter((warehouse) =>
    isAdmin || user.warehouseScopes.some((scope) => scope.warehouseId === warehouse.warehouseId))
  const activeWarehouses = scopedWarehouses.filter((warehouse) => warehouse.isActive)
  const orderOptionQueries = [suppliersQuery, productsQuery, currenciesQuery]
  const orderOptionsLoading = orderOptionQueries.some((query) => query.loading)
  const orderOptionsError = orderOptionQueries.some((query) => query.error !== null)
  const missingOrderOptions = [
    activeSuppliers.length === 0 ? 'nhà cung cấp hoạt động' : null,
    activeProducts.length === 0 ? 'sản phẩm hoạt động' : null,
    activeCurrencies.length === 0 ? 'tiền tệ hoạt động' : null,
  ].filter((label): label is string => label !== null)
  const canCreateOrder = isAdmin
    && !orderOptionsLoading
    && !orderOptionsError
    && missingOrderOptions.length === 0
  const canCreateReceipt =
    (isAdmin || hasStaffScope)
    &&
    eligibleOrderCount > 0
    && !warehousesQuery.loading
    && !warehousesQuery.error
    && activeWarehouses.length > 0
  const invalidReceiptDateRange = Boolean(
    receiptFromDate && receiptToDate && receiptFromDate > receiptToDate,
  )
  const hasReceiptFilters = Boolean(
    search.trim() || receiptStatus || receiptSupplierId || receiptWarehouseId || receiptFromDate || receiptToDate,
  )
  const receiptKpis = [
    { label: 'Phiếu trong kết quả', value: receipts.length, tone: 'blue', icon: 'receiving' as const },
    { label: 'Phiếu nháp', value: receipts.filter((receipt) => receipt.status === 'Draft').length, tone: 'neutral', icon: 'request' as const },
    { label: 'Chờ quản lý duyệt', value: receipts.filter((receipt) => receipt.status === 'PendingApproval').length, tone: 'amber', icon: 'clock' as const },
    {
      label: 'Đã ghi nhận tồn',
      value: receipts.filter((receipt) => ['Accepted', 'PartiallyAccepted'].includes(receipt.status)).length,
      tone: 'teal',
      icon: 'inventory' as const,
    },
  ]
  const orderKpis = [
    { label: 'Đơn mua trong danh sách', value: filteredOrders.length, tone: 'blue', icon: 'request' as const },
    { label: 'Đơn nháp', value: filteredOrders.filter((order) => order.status === 'Draft').length, tone: 'neutral', icon: 'clock' as const },
    { label: 'Chờ duyệt', value: filteredOrders.filter((order) => order.status === 'Submitted').length, tone: 'amber', icon: 'receiving' as const },
    {
      label: 'Đủ điều kiện nhận',
      value: filteredOrders.filter((order) => ['Approved', 'PartiallyReceived'].includes(order.status)).length,
      tone: 'teal',
      icon: 'inventory' as const,
    },
  ]
  const activeKpis = tab === 'receipts' ? receiptKpis : orderKpis
  const activeListLoading = tab === 'receipts' ? receiptsQuery.loading : ordersQuery.loading
  const activeListError = tab === 'receipts' ? receiptsQuery.error : ordersQuery.error

  function clearReceiptFilters() {
    setSearch('')
    setReceiptStatus('')
    setReceiptSupplierId('')
    setReceiptWarehouseId('')
    setReceiptFromDate('')
    setReceiptToDate('')
  }

  async function updateOrderStatus(order: PurchaseOrderResponse, action: 'submit' | 'approve' | 'cancel') {
    const actionLabels = { submit: 'gửi duyệt', approve: 'duyệt', cancel: 'hủy' }
    if (!window.confirm(`Xác nhận ${actionLabels[action]} đơn ${order.poNumber}?`)) return
    setActionError(null)
    setNotice(null)
    try {
      if (action === 'submit') await receivingApi.submitPurchaseOrder(order.purchaseOrderId)
      if (action === 'approve') await receivingApi.approvePurchaseOrder(order.purchaseOrderId)
      if (action === 'cancel') await receivingApi.cancelPurchaseOrder(order.purchaseOrderId)
      setNotice(`Đã ${actionLabels[action]} đơn mua ${order.poNumber}.`)
      ordersQuery.reload()
    } catch (error) {
      setActionError(getErrorMessage(error))
    }
  }

  const orderColumns = [
    {
      key: 'order',
      title: 'Đơn mua',
      render: (order: PurchaseOrderResponse) => (
        <div className="table-main-cell"><strong>{order.poNumber}</strong><small>{order.supplierName}</small></div>
      ),
    },
    {
      key: 'date',
      title: 'Ngày đặt',
      render: (order: PurchaseOrderResponse) => formatDate(order.orderDate),
    },
    {
      key: 'lines',
      title: 'Sản phẩm',
      align: 'right' as const,
      render: (order: PurchaseOrderResponse) => order.lines.length,
    },
    {
      key: 'currency',
      title: 'Tiền tệ',
      render: (order: PurchaseOrderResponse) => `${order.currencyCode} · tỷ giá ${order.exchangeRate}`,
    },
    {
      key: 'status',
      title: 'Trạng thái',
      render: (order: PurchaseOrderResponse) => (
        <span className={`receiving-status receiving-status--${statusTone(order.status)}`}>{statusText(order.status)}</span>
      ),
    },
    {
      key: 'actions',
      title: 'Thao tác',
      align: 'right' as const,
      render: (order: PurchaseOrderResponse) => (
        <div className="table-actions">
          {order.status === 'Draft' ? (
            <PermissionButton className="btn btn-small btn-secondary" onClick={() => void updateOrderStatus(order, 'submit')} permissionCode="receiving.submit" type="button">Gửi duyệt</PermissionButton>
          ) : null}
          {order.status === 'Submitted' ? (
            <PermissionButton className="btn btn-small btn-primary" onClick={() => void updateOrderStatus(order, 'approve')} permissionCode="receiving.approve" type="button">Duyệt</PermissionButton>
          ) : null}
          {order.status === 'Draft' || order.status === 'Submitted' ? (
            <PermissionButton className="btn btn-small btn-danger-ghost" onClick={() => void updateOrderStatus(order, 'cancel')} permissionCode="receiving.cancel" type="button">Hủy</PermissionButton>
          ) : null}
        </div>
      ),
    },
  ]

  const receiptColumns = [
    {
      key: 'receipt',
      title: 'Phiếu nhập',
      render: (receipt: GoodsReceiptListItemResponse) => (
        <div className="table-main-cell"><strong>{receipt.receiptNumber}</strong><small>Đơn {receipt.poNumber}</small></div>
      ),
    },
    { key: 'supplier', title: 'Nhà cung cấp', render: (receipt: GoodsReceiptListItemResponse) => receipt.supplierName },
    { key: 'warehouse', title: 'Kho nhận', render: (receipt: GoodsReceiptListItemResponse) => receipt.warehouseName },
    { key: 'date', title: 'Ngày tạo', render: (receipt: GoodsReceiptListItemResponse) => formatDate(receipt.receivedAt) },
    { key: 'lines', title: 'Dòng hàng', align: 'right' as const, render: (receipt: GoodsReceiptListItemResponse) => receipt.lineCount },
    { key: 'status', title: 'Trạng thái', render: (receipt: GoodsReceiptListItemResponse) =>
      <span className={`receiving-status receiving-status--${statusTone(receipt.status)}`}>{statusText(receipt.status)}</span> },
    {
      key: 'actions',
      title: 'Thao tác',
      align: 'right' as const,
      render: (receipt: GoodsReceiptListItemResponse) => (
        <button
          aria-haspopup="dialog"
          className={`btn btn-small btn-primary receiving-row-action${selectedReceiptId === receipt.goodsReceiptId ? ' is-selected' : ''}`}
          onClick={() => setSelectedReceiptId(receipt.goodsReceiptId)}
          type="button"
        >
          Mở phiếu
        </button>
      ),
    },
  ]

  return (
    <div className="wms-page receiving-page">
      <PageHeading
        action={(
          <div className="receiving-header-actions">
            <div className={`receiving-sync-pill${activeListError || invalidReceiptDateRange ? ' has-error' : ''}`} role="status">
              <span className="receiving-sync-dot" />
              <span>
                {invalidReceiptDateRange
                  ? 'Kiểm tra khoảng ngày'
                  : activeListLoading
                    ? 'Đang đồng bộ'
                    : activeListError
                      ? 'Lỗi đồng bộ'
                      : 'Đã đồng bộ'}
              </span>
            </div>
            <div className="receiving-quick-actions" aria-label="Thao tác nhanh">
              {isAdmin ? (
                <PermissionButton
                  className={tab === 'orders' ? 'btn btn-primary' : 'btn btn-secondary'}
                  disabled={!canCreateOrder}
                  onClick={() => setCreateOrder(true)}
                  permissionCode="receiving.create"
                  type="button"
                >
                  + Đơn mua
                </PermissionButton>
              ) : null}
              {isAdmin || hasStaffScope ? (
                <PermissionButton
                  className={tab === 'receipts' ? 'btn btn-primary' : 'btn btn-secondary'}
                  disabled={!canCreateReceipt}
                  onClick={() => setCreateReceipt(true)}
                  permissionCode="receiving.create"
                  type="button"
                >
                  + Phiếu nhập
                </PermissionButton>
              ) : null}
            </div>
          </div>
        )}
        description="Theo dõi đơn mua, kiểm nhận, chất lượng và xác nhận nhập vào tồn kho."
        eyebrow="Nghiệp vụ kho"
        title="Nhập hàng"
      />
      <section aria-label="Quy trình nhập hàng" className="receiving-process">
        <div className="receiving-process-heading">
          <Icon name="receiving" size={17} />
          <strong>Luồng nhập kho</strong>
          <span>Chỉ lượng được chấp nhận và put-away mới ghi tăng tồn.</span>
        </div>
        <ol className="receiving-process-steps">
          <li><span>01</span><strong>Đơn mua duyệt</strong></li>
          <li><span>02</span><strong>Tạo phiếu</strong></li>
          <li><span>03</span><strong>Kiểm nhận</strong></li>
          <li><span>04</span><strong>Gửi chờ duyệt</strong></li>
          <li><span>05</span><strong>QC & duyệt</strong></li>
          <li><span>06</span><strong>Put-away</strong></li>
        </ol>
      </section>
      <section aria-label={tab === 'receipts' ? 'Thống kê phiếu nhập' : 'Thống kê đơn mua'} className="receiving-kpi-strip">
        {activeKpis.map((kpi) => (
          <div className={`receiving-kpi receiving-kpi-${kpi.tone}`} key={kpi.label}>
            <span className="receiving-kpi-label"><Icon name={kpi.icon} size={15} />{kpi.label}</span>
            <strong>
              {activeListError || (tab === 'receipts' && invalidReceiptDateRange)
                ? '—'
                : activeListLoading
                  ? '…'
                  : kpi.value.toLocaleString('vi-VN')}
            </strong>
            <small>
              {activeListError
                ? 'Không tải được dữ liệu'
                : tab === 'receipts' && invalidReceiptDateRange
                  ? 'Khoảng ngày không hợp lệ'
                  : 'Theo kết quả hiện tại'}
            </small>
          </div>
        ))}
      </section>
      {notice ? <NoticeBanner message={notice} onDismiss={() => setNotice(null)} /> : null}
      {actionError ? <ErrorBanner message={actionError} /> : null}
      {suppliersQuery.error ? <ErrorBanner message={`Không tải được nhà cung cấp: ${suppliersQuery.error}`} onRetry={suppliersQuery.reload} /> : null}
      {productsQuery.error ? <ErrorBanner message={`Không tải được sản phẩm: ${productsQuery.error}`} onRetry={productsQuery.reload} /> : null}
      {currenciesQuery.error ? <ErrorBanner message={`Không tải được tiền tệ: ${currenciesQuery.error}`} onRetry={currenciesQuery.reload} /> : null}
      {warehousesQuery.error ? <ErrorBanner message={`Không tải được kho: ${warehousesQuery.error}`} onRetry={warehousesQuery.reload} /> : null}
      {countriesQuery.error ? <ErrorBanner message={`Không tải được quốc gia: ${countriesQuery.error}`} onRetry={countriesQuery.reload} /> : null}
      {manufacturersQuery.error ? <ErrorBanner message={`Không tải được nhà sản xuất: ${manufacturersQuery.error}`} onRetry={manufacturersQuery.reload} /> : null}
      {tab === 'orders' && !orderOptionsLoading && !orderOptionsError && missingOrderOptions.length > 0 ? (
        <div className="alert alert-info">
          Chưa thể tạo đơn mua vì chưa có {missingOrderOptions.join(', ')} trong dữ liệu backend.
        </div>
      ) : null}
      {tab === 'orders' && orderOptionsLoading ? (
        <div className="alert alert-info">Đang tải nhà cung cấp, sản phẩm và tiền tệ để tạo đơn mua…</div>
      ) : null}
      {tab === 'receipts' && eligibleOrderCount > 0 && !warehousesQuery.loading && !warehousesQuery.error && activeWarehouses.length === 0 ? (
        <div className="alert alert-info">Chưa có kho đang hoạt động; hiện chưa thể tạo phiếu nhập.</div>
      ) : null}
      {tab === 'receipts' && invalidReceiptDateRange ? (
        <div className="alert alert-error" role="alert">Ngày bắt đầu không được sau ngày kết thúc.</div>
      ) : null}

      <section className="panel receiving-workspace">
        <div className="receiving-tabs" role="tablist" aria-label="Nhập hàng">
          <button
            aria-selected={tab === 'receipts'}
            className={tab === 'receipts' ? 'receiving-tab active' : 'receiving-tab'}
            onClick={() => { setTab('receipts'); setSearch('') }}
            role="tab"
            type="button"
          >
            Phiếu nhập             <span>{receiptsQuery.loading ? '…' : receipts.length}</span>
          </button>
          {isAdmin ? (
            <button
              aria-selected={tab === 'orders'}
              className={tab === 'orders' ? 'receiving-tab active' : 'receiving-tab'}
              onClick={() => { setTab('orders'); setSearch('') }}
              role="tab"
              type="button"
            >
              Đơn mua             <span>{ordersQuery.loading ? '…' : orders.length}</span>
            </button>
          ) : null}
        </div>
        <div className="table-toolbar">
          <div className="table-toolbar-copy">
            <strong>{tab === 'receipts' ? 'Danh sách phiếu nhập' : 'Danh sách đơn mua hàng'}</strong>
            <span>{tab === 'receipts' ? `${filteredReceipts.length} phiếu trong kết quả` : `${filteredOrders.length} đơn`}</span>
          </div>
          <div className="table-filters">
            <label className="search-box">
              <span aria-hidden="true">⌕</span>
              <input
                aria-label={tab === 'receipts' ? 'Tìm phiếu nhập' : 'Tìm đơn mua'}
                onChange={(event) => setSearch(event.target.value)}
                placeholder={tab === 'receipts' ? 'Tìm mã phiếu, đơn mua, nhà cung cấp…' : 'Tìm mã đơn, nhà cung cấp…'}
                value={search}
              />
            </label>
            {tab === 'receipts' ? (
              <>
                <select
                  aria-label="Lọc trạng thái phiếu nhập"
                  onChange={(event) => setReceiptStatus(event.target.value)}
                  value={receiptStatus}
                >
                  <option value="">Tất cả trạng thái</option>
                  <option value="Draft">Nháp</option>
                  <option value="Checking">Đang kiểm nhận</option>
                  <option value="PendingApproval">Chờ quản lý duyệt</option>
                  <option value="Returned">Cần xử lý lại</option>
                  <option value="Accepted">Đã nhập kho</option>
                  <option value="PartiallyAccepted">Nhập một phần</option>
                  <option value="Rejected">Từ chối</option>
                  <option value="Cancelled">Đã hủy</option>
                </select>
                <select
                  aria-label="Lọc nhà cung cấp"
                  onChange={(event) => setReceiptSupplierId(event.target.value)}
                  value={receiptSupplierId}
                >
                  <option value="">Tất cả nhà cung cấp</option>
                  {(suppliersQuery.data ?? []).map((supplier) => (
                    <option key={supplier.supplierId} value={supplier.supplierId}>
                      {supplier.supplierCode} — {supplier.supplierName}
                    </option>
                  ))}
                </select>
                <select
                  aria-label="Lọc kho nhận"
                  onChange={(event) => setReceiptWarehouseId(event.target.value)}
                  value={receiptWarehouseId}
                >
                  <option value="">Tất cả kho</option>
                  {scopedWarehouses.map((warehouse) => (
                    <option key={warehouse.warehouseId} value={warehouse.warehouseId}>
                      {warehouse.warehouseCode} — {warehouse.warehouseName}
                    </option>
                  ))}
                </select>
                <label className="receiving-date-filter">
                  <span>Từ ngày</span>
                  <input
                    aria-label="Phiếu nhập từ ngày"
                    max={receiptToDate || undefined}
                    onChange={(event) => setReceiptFromDate(event.target.value)}
                    type="date"
                    value={receiptFromDate}
                  />
                </label>
                <label className="receiving-date-filter">
                  <span>Đến ngày</span>
                  <input
                    aria-label="Phiếu nhập đến ngày"
                    min={receiptFromDate || undefined}
                    onChange={(event) => setReceiptToDate(event.target.value)}
                    type="date"
                    value={receiptToDate}
                  />
                </label>
                <button className="btn btn-small btn-secondary" onClick={clearReceiptFilters} type="button">
                  Xóa lọc
                </button>
              </>
            ) : null}
          </div>
        </div>
        {tab === 'receipts' ? (
          <>
            {receiptsQuery.error ? <ErrorBanner message={receiptsQuery.error} onRetry={receiptsQuery.reload} /> : null}
            <DataTable
              columns={receiptColumns}
              emptyMessage={hasReceiptFilters
                ? 'Không có phiếu nhập phù hợp với bộ lọc hiện tại.'
                : 'Chưa có phiếu nhập trong dữ liệu backend.'}
              getKey={(receipt) => receipt.goodsReceiptId}
              loading={receiptsQuery.loading}
              rows={invalidReceiptDateRange ? EMPTY_RECEIPTS : filteredReceipts}
            />
          </>
        ) : (
          <>
            {ordersQuery.error ? <ErrorBanner message={ordersQuery.error} onRetry={ordersQuery.reload} /> : null}
            <DataTable
              columns={orderColumns}
              emptyMessage="Chưa có đơn mua trong dữ liệu backend."
              getKey={(order) => order.purchaseOrderId}
              loading={ordersQuery.loading}
              rows={filteredOrders}
            />
          </>
        )}
        {tab === 'receipts' && eligibleOrderCount === 0 ? (
          <p className="receiving-hint">Hiện chưa có đơn mua ở trạng thái Đã duyệt hoặc Nhận một phần để tạo phiếu nhập.</p>
        ) : null}
      </section>

      {createOrder ? (
        <CreatePurchaseOrderDialog
          currencies={currenciesQuery.data ?? []}
          onClose={() => setCreateOrder(false)}
          onSaved={() => {
            setCreateOrder(false)
            setTab('orders')
            setNotice('Đã tạo đơn mua nháp. Gửi duyệt và duyệt đơn trước khi tạo phiếu nhập.')
            ordersQuery.reload()
          }}
          products={productsQuery.data ?? []}
          suppliers={suppliersQuery.data ?? []}
        />
      ) : null}
      {createReceipt ? (
        <CreateReceiptDialog
          onClose={() => setCreateReceipt(false)}
          onSaved={() => {
            setCreateReceipt(false)
            setNotice('Đã tạo phiếu nhập nháp; chưa ghi nhận tồn kho.')
            receiptsQuery.reload()
            ordersQuery.reload()
          }}
          orders={orders}
          warehouses={activeWarehouses}
        />
      ) : null}
      {selectedReceiptId !== null ? (
        orderQuery.loading ? (
          <Modal onClose={() => setSelectedReceiptId(null)} title="Đang tải phiếu nhập"><p>Đang tải dữ liệu…</p></Modal>
        ) : orderQuery.error ? (
          <Modal onClose={() => setSelectedReceiptId(null)} title="Không tải được phiếu nhập">
            <ErrorBanner message={orderQuery.error} onRetry={orderQuery.reload} />
          </Modal>
        ) : orderQuery.data ? (
          <ReceiptDetailDialog
            countries={countriesQuery.data ?? []}
            manufacturers={manufacturersQuery.data ?? []}
            allowEdit={isAdmin || user.warehouseScopes.some((scope) =>
              scope.warehouseId === orderQuery.data?.warehouseId && scope.assignmentRole === 'Staff')}
            allowReview={isAdmin || user.warehouseScopes.some((scope) =>
              scope.warehouseId === orderQuery.data?.warehouseId && scope.assignmentRole === 'Manager')}
            allowQualityControl={user.warehouseScopes.some((scope) =>
              scope.warehouseId === orderQuery.data?.warehouseId && scope.assignmentRole === 'QualityControl')}
            onChanged={() => {
              setNotice(null)
              orderQuery.reload()
              receiptsQuery.reload()
              ordersQuery.reload()
            }}
            onClose={() => setSelectedReceiptId(null)}
            receipt={orderQuery.data}
          />
        ) : null
      ) : null}
    </div>
  )
}

export default ReceivingPage
