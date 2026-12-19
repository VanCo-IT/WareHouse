import { useMemo, useState } from 'react'
import { Link } from 'react-router-dom'
import type { FormEvent } from 'react'
import {
  DataTable,
  ErrorBanner,
  Modal,
  NoticeBanner,
} from '../components/Ui'
import { PermissionButton } from '../components/PermissionButton'
import { useApiQuery } from '../hooks/useApiQuery'
import { getErrorMessage } from '../services/apiClient'
import { outboundApi, outboundRoutes } from '../services/outboundApi'
import type {
  ConfirmOutboundOrderRequest,
  CreateOutboundOrderLineRequest,
  CreateOutboundOrderRequest,
  OutboundAllocationRequest,
  OutboundAvailableStockResponse,
  OutboundDeliveryListItemResponse,
  OutboundDeliveryResponse,
  OutboundOptionsResponse,
  OutboundOrderLineResponse,
  OutboundOrderListItemResponse,
  OutboundOrderResponse,
  SaveOutboundDeliveryQualityCheckRequest,
  ShipOutboundDeliveryLineRequest,
} from '../types/contracts'

type OutboundTab = 'orders' | 'deliveries'
type AllocationEditor = {
  salesOrderDetailId: number
  lotId: string
  binId: string
  quantity: string
}

const EMPTY_ORDERS: OutboundOrderListItemResponse[] = []
const EMPTY_DELIVERIES: OutboundDeliveryListItemResponse[] = []
const EMPTY_STOCK: OutboundAvailableStockResponse[] = []
const EMPTY_OPTIONS: OutboundOptionsResponse = {
  customers: [],
  currencies: [],
  products: [],
  warehouses: [],
  employees: [],
}

function queryPath(
  path: string,
  values: Record<string, string | number | undefined>,
) {
  const query = new URLSearchParams()
  Object.entries(values).forEach(([key, value]) => {
    if (value !== undefined && String(value).length > 0) query.set(key, String(value))
  })
  const suffix = query.toString()
  return suffix.length > 0 ? `${path}?${suffix}` : path
}

function formatQuantity(value: number) {
  return new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 3 }).format(value)
}

function statusText(status: string) {
  const labels: Record<string, string> = {
    Draft: 'Nháp',
    Approved: 'Đã duyệt',
    Confirmed: 'Đã giữ chỗ',
    PartiallyDelivered: 'Giao một phần',
    Delivered: 'Đã xuất đủ',
    Cancelled: 'Đã hủy',
    Picking: 'Đang soạn hàng',
    Shipped: 'Đã xuất kho',
    Failed: 'Giao thất bại',
    Pending: 'Chờ kiểm tra',
    Pass: 'Đạt',
    Fail: 'Không đạt',
    NotApplicable: 'Không áp dụng',
  }
  return labels[status] ?? status
}

function statusTone(status: string) {
  if (['Delivered', 'Pass', 'Passed'].includes(status)) return 'success'
  if (['Draft', 'PartiallyDelivered', 'Pending'].includes(status)) return 'warning'
  if (['Approved', 'Confirmed', 'Picking'].includes(status)) return 'progress'
  if (['Shipped'].includes(status)) return 'info'
  if (['Cancelled', 'Failed', 'Fail', 'Rejected'].includes(status)) return 'danger'
  return 'neutral'
}

function CreateOrderDialog({
  options,
  onClose,
  onSaved,
}: {
  options: OutboundOptionsResponse
  onClose: () => void
  onSaved: (order: OutboundOrderResponse) => void
}) {
  const [customerId, setCustomerId] = useState('')
  const [currencyId, setCurrencyId] = useState('')
  const [employeeId, setEmployeeId] = useState('')
  const [exchangeRate, setExchangeRate] = useState('1')
  const [note, setNote] = useState('')
  const [lines, setLines] = useState<CreateOutboundOrderLineRequest[]>([
    { productId: 0, unitId: 0, quantity: 0, unitPrice: 0, discountAmount: 0 },
  ])
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  function updateLine(index: number, patch: Partial<CreateOutboundOrderLineRequest>) {
    setLines((current) => current.map((line, lineIndex) =>
      lineIndex === index ? { ...line, ...patch } : line))
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    if (!Number.isInteger(Number(customerId)) || !Number.isInteger(Number(currencyId))
      || Number(exchangeRate) <= 0
      || lines.some(line => line.productId <= 0 || line.unitId <= 0
        || line.quantity <= 0 || line.unitPrice < 0 || line.discountAmount < 0)) {
      setError('Kiểm tra khách hàng, tiền tệ, tỷ giá và các dòng hàng.')
      return
    }

    setSaving(true)
    try {
      const request: CreateOutboundOrderRequest = {
        customerId: Number(customerId),
        currencyId: Number(currencyId),
        exchangeRate: Number(exchangeRate),
        createdByEmployeeId: employeeId ? Number(employeeId) : null,
        note: note.trim() || null,
        lines,
      }
      onSaved(await outboundApi.createOrder(request))
    } catch (reason) {
      setError(getErrorMessage(reason))
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal className="outbound-form-modal" description="Đơn ở trạng thái nháp cho đến khi phân bổ tồn kho." onClose={onClose} title="Tạo đơn bán hàng" wide>
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        <div className="form-grid">
          <label className="form-field">
            <span>Khách hàng <b>*</b></span>
            <select onChange={(event) => setCustomerId(event.target.value)} required value={customerId}>
              <option value="">Chọn khách hàng</option>
              {options.customers.map(customer => (
                <option key={customer.customerId} value={customer.customerId}>
                  {customer.customerCode} — {customer.customerName}
                </option>
              ))}
            </select>
          </label>
          <label className="form-field">
            <span>Tiền tệ <b>*</b></span>
            <select onChange={(event) => setCurrencyId(event.target.value)} required value={currencyId}>
              <option value="">Chọn tiền tệ</option>
              {options.currencies.map(currency => (
                <option key={currency.currencyId} value={currency.currencyId}>
                  {currency.currencyCode} — {currency.currencyName}
                </option>
              ))}
            </select>
          </label>
          <label className="form-field">
            <span>Tỷ giá <b>*</b></span>
            <input min="0.000001" onChange={(event) => setExchangeRate(event.target.value)} required step="0.000001" type="number" value={exchangeRate} />
          </label>
          <label className="form-field">
            <span>Nhân viên lập</span>
            <select onChange={(event) => setEmployeeId(event.target.value)} value={employeeId}>
              <option value="">Không chọn</option>
              {options.employees.map(employee => (
                <option key={employee.employeeId} value={employee.employeeId}>
                  {employee.employeeCode} — {employee.fullName}
                </option>
              ))}
            </select>
          </label>
        </div>

        <div className="outbound-detail-section-heading">
          <h3>Sản phẩm và số lượng</h3>
          <button className="btn btn-secondary btn-small" onClick={() => setLines(current => [
            ...current,
            { productId: 0, unitId: 0, quantity: 0, unitPrice: 0, discountAmount: 0 },
          ])} type="button">Thêm dòng</button>
        </div>
        <div className="receiving-lines">
          {lines.map((line, index) => {
            const product = options.products.find(item => item.productId === line.productId)
            const selectedUnit = product?.units.find(unit => unit.unitId === line.unitId)
            const baseUnit = product?.units.find(unit => unit.isBaseUnit)
            return (
              <div className="receiving-order-line" key={index}>
                <label className="form-field">
                  <span>Sản phẩm <b>*</b></span>
                  <select
                    onChange={(event) => updateLine(index, { productId: Number(event.target.value), unitId: 0 })}
                    required
                    value={line.productId || ''}
                  >
                    <option value="">Chọn sản phẩm</option>
                    {options.products.map(item => (
                      <option key={item.productId} value={item.productId}>{item.sku} — {item.productName}</option>
                    ))}
                  </select>
                </label>
                <label className="form-field">
                  <span>Đơn vị <b>*</b></span>
                  <select
                    disabled={!product}
                    onChange={(event) => updateLine(index, { unitId: Number(event.target.value) })}
                    required
                    value={line.unitId || ''}
                  >
                    <option value="">Chọn đơn vị</option>
                    {(product?.units ?? []).map(unit => (
                      <option key={unit.unitId} value={unit.unitId}>
                        {unit.unitCode} — {unit.unitName} (1 = {unit.conversionToBase} {baseUnit?.unitName ?? 'đơn vị cơ sở'})
                      </option>
                    ))}
                  </select>
                  {selectedUnit && baseUnit ? (
                    <small className="code-text">
                      Tồn kho và giữ chỗ dùng {baseUnit.unitName}: 1 {selectedUnit.unitName} = {selectedUnit.conversionToBase} {baseUnit.unitName}.
                    </small>
                  ) : null}
                </label>
                <label className="form-field">
                  <span>Số lượng <b>*</b></span>
                  <input min="0.001" onChange={(event) => updateLine(index, { quantity: Number(event.target.value) })} required step="0.001" type="number" value={line.quantity || ''} />
                </label>
                <label className="form-field">
                  <span>Đơn giá <b>*</b></span>
                  <input min="0" onChange={(event) => updateLine(index, { unitPrice: Number(event.target.value) })} required step="0.0001" type="number" value={line.unitPrice} />
                </label>
                <label className="form-field">
                  <span>Chiết khấu</span>
                  <input min="0" onChange={(event) => updateLine(index, { discountAmount: Number(event.target.value) })} step="0.0001" type="number" value={line.discountAmount} />
                </label>
                <button
                  aria-label="Xóa dòng sản phẩm"
                  className="btn btn-small btn-danger-ghost"
                  disabled={lines.length === 1}
                  onClick={() => setLines(current => current.filter((_, lineIndex) => lineIndex !== index))}
                  type="button"
                >Xóa</button>
              </div>
            )
          })}
        </div>
        <label className="form-field">
          <span>Ghi chú</span>
          <textarea maxLength={500} onChange={(event) => setNote(event.target.value)} rows={2} value={note} />
        </label>
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Đóng</button>
          <PermissionButton className="btn btn-primary" disabled={saving} permissionCode="outbound.create" type="submit">{saving ? 'Đang lưu…' : 'Tạo đơn nháp'}</PermissionButton>
        </div>
      </form>
    </Modal>
  )
}

function AllocationRow({
  orderLines,
  orderLine,
  warehouseId,
  reservations,
  value,
  onChange,
  onRemove,
  canRemove,
}: {
  orderLines: OutboundOrderLineResponse[]
  orderLine: OutboundOrderLineResponse | undefined
  warehouseId: number
  reservations: OutboundOrderLineResponse['activeReservations']
  value: AllocationEditor
  onChange: (value: AllocationEditor) => void
  onRemove: () => void
  canRemove: boolean
}) {
  const availabilityPath = orderLine && warehouseId > 0
    ? outboundRoutes.availability(warehouseId, orderLine.productId, orderLine.unitId)
    : null
  const stockQuery = useApiQuery<OutboundAvailableStockResponse[]>(availabilityPath)
  const stockRows = stockQuery.data ?? EMPTY_STOCK
  const mergedOptions = useMemo(() => {
    const map = new Map<string, { lotId: number; binId: number; lotCode: string; binCode: string; locationCode: string; quantity: number; reserved: boolean }>()
    for (const stock of stockRows) {
      map.set(`${stock.lotId}:${stock.binId}`, {
        lotId: stock.lotId,
        binId: stock.binId,
        lotCode: stock.lotCode,
        binCode: stock.binCode,
        locationCode: stock.locationCode,
        quantity: stock.quantityAvailableInOrderUnit,
        reserved: false,
      })
    }
    for (const reservation of reservations) {
      const key = `${reservation.lotId}:${reservation.binId}`
      const current = map.get(key)
      if (current) {
        current.quantity += reservation.reservedQuantityInOrderUnit
        current.reserved = true
      } else {
        map.set(key, {
          lotId: reservation.lotId,
          binId: reservation.binId,
          lotCode: reservation.lotCode,
          binCode: reservation.binCode,
          locationCode: 'Đã giữ chỗ',
          quantity: reservation.reservedQuantityInOrderUnit,
          reserved: true,
        })
      }
    }
    return [...map.values()]
  }, [reservations, stockRows])

  return (
    <div className="receiving-order-line">
      <label className="form-field">
        <span>Dòng đơn hàng</span>
        <select
          onChange={(event) => onChange({ ...value, salesOrderDetailId: Number(event.target.value) })}
          required
          value={value.salesOrderDetailId || ''}
        >
          <option value="">Chọn sản phẩm</option>
          {orderLines.filter(line => line.quantity > line.quantityDelivered).map(line => (
            <option key={line.salesOrderDetailId} value={line.salesOrderDetailId}>{line.sku} — {line.productName}</option>
          ))}
        </select>
      </label>
      <label className="form-field">
        <span>Lô / vị trí</span>
        <select
          disabled={!orderLine || warehouseId <= 0 || stockQuery.loading}
          onChange={(event) => {
            const [lotId, binId] = event.target.value.split(':').map(Number)
            onChange({ ...value, lotId: String(lotId || ''), binId: String(binId || '') })
          }}
          required
          value={value.lotId && value.binId ? `${value.lotId}:${value.binId}` : ''}
        >
          <option value="">{stockQuery.loading ? 'Đang tải tồn…' : 'Chọn lô / vị trí'}</option>
          {mergedOptions.map(option => (
            <option key={`${option.lotId}:${option.binId}`} value={`${option.lotId}:${option.binId}`}>
              {option.lotCode} · {option.binCode} · khả dụng {formatQuantity(option.quantity)}
              {option.reserved ? ' (có giữ chỗ)' : ''}
            </option>
          ))}
        </select>
        {stockQuery.error ? <small className="field-error">{stockQuery.error}</small> : null}
      </label>
      <label className="form-field">
        <span>Số lượng ({orderLine?.unitCode ?? 'đơn vị'})</span>
        <input min="0.001" onChange={(event) => onChange({ ...value, quantity: event.target.value })} required step="0.001" type="number" value={value.quantity} />
      </label>
      <button aria-label="Xóa phân bổ" className="btn btn-small btn-danger-ghost" disabled={!canRemove} onClick={onRemove} type="button">Xóa</button>
    </div>
  )
}

function OrderDialog({
  orderId,
  options,
  onClose,
  onChanged,
  onOpenDelivery,
}: {
  orderId: number
  options: OutboundOptionsResponse
  onClose: () => void
  onChanged: () => void
  onOpenDelivery: (id: number) => void
}) {
  const orderQuery = useApiQuery<OutboundOrderResponse>(outboundRoutes.order(orderId))
  const order = orderQuery.data
  const [allocations, setAllocations] = useState<AllocationEditor[]>([])
  const [warehouseId, setWarehouseId] = useState('')
  const [addressId, setAddressId] = useState('')
  const [mode, setMode] = useState<'details' | 'allocate'>('details')
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  function beginAllocation(currentOrder: OutboundOrderResponse) {
    setWarehouseId('')
    const customer = options.customers.find(item => item.customerId === currentOrder.customerId)
    const defaultAddress = customer?.addresses.find(item => item.isDefault) ?? customer?.addresses[0]
    setAddressId(defaultAddress ? String(defaultAddress.addressId) : '')
    const rows = currentOrder.lines.flatMap(line => {
      const remaining = line.quantity - line.quantityDelivered
      if (remaining <= 0) return []
      if (line.activeReservations.length > 0) {
        return line.activeReservations.map(reservation => ({
          salesOrderDetailId: line.salesOrderDetailId,
          lotId: String(reservation.lotId),
          binId: String(reservation.binId),
          quantity: String(reservation.reservedQuantityInOrderUnit),
        }))
      }
      return [{
        salesOrderDetailId: line.salesOrderDetailId,
        lotId: '',
        binId: '',
        quantity: String(remaining),
      }]
    })
    setAllocations(rows)
    setMode('allocate')
  }

  async function confirmOrder(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!order) return
    setError(null)
    const items: OutboundAllocationRequest[] = allocations.map(item => ({
      salesOrderDetailId: item.salesOrderDetailId,
      lotId: Number(item.lotId),
      binId: Number(item.binId),
      quantity: Number(item.quantity),
    }))
    const quantities = new Map<number, number>()
    for (const item of items) {
      quantities.set(item.salesOrderDetailId, (quantities.get(item.salesOrderDetailId) ?? 0) + item.quantity)
    }
    const valid = order.lines.every(line => {
      const expected = line.quantity - line.quantityDelivered
      return expected <= 0 ? !quantities.has(line.salesOrderDetailId)
        : Math.round((quantities.get(line.salesOrderDetailId) ?? 0) * 1000) === Math.round(expected * 1000)
    })
    if (!valid || items.some(item => item.lotId <= 0 || item.binId <= 0 || item.quantity <= 0)) {
      setError('Phân bổ đủ số lượng còn lại cho từng dòng đơn; chọn lô và vị trí hợp lệ.')
      return
    }
    setSaving(true)
    try {
      const request: ConfirmOutboundOrderRequest = {
        warehouseId: Number(warehouseId),
        deliveryAddressId: addressId ? Number(addressId) : null,
        allocations: items,
      }
      await outboundApi.confirmOrder(order.salesOrderId, request)
      orderQuery.reload()
      onChanged()
      setMode('details')
    } catch (reason) {
      setError(getErrorMessage(reason))
    } finally {
      setSaving(false)
    }
  }

  async function cancelOrder() {
    if (!order) return
    setSaving(true)
    setError(null)
    try {
      await outboundApi.cancelOrder(order.salesOrderId)
      orderQuery.reload()
      onChanged()
    } catch (reason) {
      setError(getErrorMessage(reason))
    } finally {
      setSaving(false)
    }
  }

  async function approveOrder() {
    if (!order) return
    setSaving(true)
    setError(null)
    try {
      await outboundApi.approveOrder(order.salesOrderId)
      orderQuery.reload()
      onChanged()
    } catch (reason) {
      setError(getErrorMessage(reason))
    } finally {
      setSaving(false)
    }
  }

  const customer = order ? options.customers.find(item => item.customerId === order.customerId) : undefined
  const canPrepare = order?.status === 'Approved' || order?.status === 'PartiallyDelivered'

  return (
    <Modal
      className="outbound-detail-modal"
      description={order ? `${order.salesOrderNumber} · ${order.customerName} · ${statusText(order.status)}` : undefined}
      onClose={onClose}
      title={mode === 'allocate' ? 'Phân bổ tồn kho' : 'Chi tiết đơn bán hàng'}
      wide
    >
      {orderQuery.error ? <ErrorBanner message={orderQuery.error} onRetry={orderQuery.reload} /> : null}
      {error ? <ErrorBanner message={error} /> : null}
      {orderQuery.loading || !order ? <p>Đang tải đơn hàng…</p> : mode === 'allocate' ? (
        <form className="form-stack" onSubmit={(event) => void confirmOrder(event)}>
          <div className="form-grid">
            <label className="form-field">
              <span>Kho xuất <b>*</b></span>
              <select onChange={(event) => setWarehouseId(event.target.value)} required value={warehouseId}>
                <option value="">Chọn kho</option>
                {options.warehouses.map(warehouse => (
                  <option key={warehouse.warehouseId} value={warehouse.warehouseId}>
                    {warehouse.warehouseCode} — {warehouse.warehouseName}
                  </option>
                ))}
              </select>
            </label>
            <label className="form-field">
              <span>Địa chỉ giao hàng</span>
              <select onChange={(event) => setAddressId(event.target.value)} value={addressId}>
                <option value="">Không chọn</option>
                {(customer?.addresses ?? []).map(address => (
                  <option key={address.addressId} value={address.addressId}>
                    {address.addressLine}{address.district ? `, ${address.district}` : ''}{address.province ? `, ${address.province}` : ''}
                  </option>
                ))}
              </select>
            </label>
          </div>
          {customer && customer.addresses.length === 0 ? (
            <p className="receiving-hint">
              Khách hàng chưa có địa chỉ giao hàng. <Link to="/customers">Mở quản lý khách hàng</Link> để bổ sung.
            </p>
          ) : null}
          <div className="notice-box">
            Đơn phải được Admin duyệt trước. Tồn kho được giữ chỗ khi phân bổ; chỉ bị trừ khi xác nhận xuất kho.
          </div>
          <div className="outbound-detail-section-heading">
            <h3>Chọn lô và vị trí xuất</h3>
            <button
              className="btn btn-secondary btn-small"
              onClick={() => setAllocations(current => [...current, {
                salesOrderDetailId: order.lines.find(line => line.quantity > line.quantityDelivered)?.salesOrderDetailId ?? 0,
                lotId: '',
                binId: '',
                quantity: '',
              }])}
              type="button"
            >Thêm phân bổ</button>
          </div>
          <div className="receiving-lines">
            {allocations.map((allocation, index) => {
              const line = order.lines.find(item => item.salesOrderDetailId === allocation.salesOrderDetailId)
              return (
                <AllocationRow
                  canRemove={allocations.length > 1}
                  key={`${allocation.salesOrderDetailId}-${index}`}
                  onChange={(value) => setAllocations(current => current.map((item, itemIndex) => itemIndex === index ? value : item))}
                  onRemove={() => setAllocations(current => current.filter((_, itemIndex) => itemIndex !== index))}
                  orderLines={order.lines}
                  orderLine={line}
                  reservations={line?.activeReservations ?? []}
                  value={allocation}
                  warehouseId={Number(warehouseId)}
                />
              )
            })}
          </div>
          <div className="modal-actions">
            <button className="btn btn-secondary" disabled={saving} onClick={() => setMode('details')} type="button">Quay lại</button>
            <PermissionButton className="btn btn-primary" disabled={saving || !warehouseId} permissionCode="outbound.prepare" type="submit">{saving ? 'Đang giữ chỗ…' : 'Giữ chỗ và tạo phiếu xuất'}</PermissionButton>
          </div>
        </form>
      ) : (
        <div className="form-stack outbound-detail-body">
          <div className="outbound-detail-summary">
            <span>Trạng thái</span><strong><span className={`outbound-status outbound-status--${statusTone(order.status)}`}>{statusText(order.status)}</span></strong>
            <span>Ngày tạo</span><strong>{new Intl.DateTimeFormat('vi-VN', { dateStyle: 'medium' }).format(new Date(order.orderDate))}</strong>
            <span>Tiền tệ / tỷ giá</span><strong>{order.currencyCode} / {order.exchangeRate}</strong>
            {order.note ? <><span>Ghi chú</span><strong>{order.note}</strong></> : null}
          </div>
          <div className="table-scroll">
            <table className="data-table">
              <thead><tr><th>Sản phẩm</th><th className="outbound-quantity-column">Đặt</th><th className="outbound-quantity-column">Đã giao</th><th className="outbound-quantity-column">Giá</th><th className="outbound-quantity-column">Giữ chỗ</th></tr></thead>
              <tbody>
                {order.lines.map(line => (
                  <tr key={line.salesOrderDetailId}>
                    <td><span className="table-main-cell"><strong>{line.sku}</strong><small>{line.productName}</small></span></td>
                    <td className="outbound-quantity-column">{formatQuantity(line.quantity)} {line.unitCode}</td>
                    <td className="outbound-quantity-column actual">{formatQuantity(line.quantityDelivered)} {line.unitCode}</td>
                    <td className="outbound-quantity-column">{formatQuantity(line.unitPrice)} {order.currencyCode}</td>
                    <td className="outbound-quantity-column reserved">{formatQuantity(line.activeReservations.reduce((sum, item) => sum + item.reservedQuantityInOrderUnit, 0))} {line.unitCode}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="outbound-detail-section-heading"><h3>Phiếu xuất</h3></div>
          {order.deliveries.length === 0 ? <p>Chưa có phiếu xuất.</p> : order.deliveries.map(delivery => (
            <div className="outbound-delivery-reference" key={delivery.deliveryId}>
              <strong>{delivery.deliveryNumber}</strong>
              <span>{delivery.warehouseCode}</span>
              <span className={`outbound-status outbound-status--${statusTone(delivery.status)}`}>{statusText(delivery.status)}</span>
              <button className="btn btn-link btn-small" onClick={() => onOpenDelivery(delivery.deliveryId)} type="button">Mở phiếu</button>
            </div>
          ))}
          <div className="modal-actions">
            {order.status === 'Draft' ? (
              <PermissionButton
                className="btn btn-primary"
                disabled={saving}
                onClick={() => void approveOrder()}
                permissionCode="outbound.approve"
                type="button"
              >
                Admin duyệt đơn
              </PermissionButton>
            ) : null}
            {canPrepare ? <PermissionButton className="btn btn-primary" disabled={saving} onClick={() => beginAllocation(order)} permissionCode="outbound.prepare" type="button">Phân bổ và giữ chỗ</PermissionButton> : null}
            {order.status === 'Draft' || order.status === 'Approved' ? (
              <PermissionButton className="btn btn-danger-ghost" disabled={saving} onClick={() => void cancelOrder()} permissionCode="outbound.cancel" type="button">Hủy đơn</PermissionButton>
            ) : null}
            <button className="btn btn-secondary" onClick={onClose} type="button">Đóng</button>
          </div>
        </div>
      )}
    </Modal>
  )
}

function DeliveryDialog({
  deliveryId,
  onClose,
  onChanged,
}: {
  deliveryId: number
  onClose: () => void
  onChanged: () => void
}) {
  const deliveryQuery = useApiQuery<OutboundDeliveryResponse>(outboundRoutes.delivery(deliveryId))
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [qualityOpen, setQualityOpen] = useState(false)
  const [shipOpen, setShipOpen] = useState(false)
  const [shipQuantities, setShipQuantities] = useState<Record<number, string>>({})
  const delivery = deliveryQuery.data

  async function runAction(action: () => Promise<OutboundDeliveryResponse>): Promise<boolean> {
    setError(null)
    setBusy(true)
    try {
      await action()
      deliveryQuery.reload()
      onChanged()
      return true
    } catch (reason) {
      setError(getErrorMessage(reason))
      return false
    } finally {
      setBusy(false)
    }
  }

  function openShipDialog() {
    if (!delivery) return
    const latest = delivery.inspectionHistory[0]
    setShipQuantities(Object.fromEntries(delivery.lines.map(line => {
      const checks = latest?.checks.filter(check => check.deliveryDetailId === line.deliveryDetailId) ?? []
      const passed = checks.length > 0 && checks.every(check => check.result === 'Pass')
      return [line.deliveryDetailId, String(passed ? line.quantity : 0)]
    })))
    setShipOpen(true)
  }

  async function submitShipment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!delivery) return
    setError(null)
    const lines: ShipOutboundDeliveryLineRequest[] = delivery.lines.map(line => ({
      deliveryDetailId: line.deliveryDetailId,
      actualShippedQuantity: Number(shipQuantities[line.deliveryDetailId] ?? 0),
    }))
    if (lines.some((line, index) =>
      !Number.isFinite(line.actualShippedQuantity)
      || line.actualShippedQuantity < 0
      || line.actualShippedQuantity > delivery.lines[index].quantity
      || Math.round(line.actualShippedQuantity * 1000) !== line.actualShippedQuantity * 1000)) {
      setError('Số lượng thực xuất phải từ 0 đến số lượng dự kiến, tối đa 3 chữ số thập phân.')
      return
    }
    if (!lines.some(line => line.actualShippedQuantity > 0)) {
      setError('Cần có ít nhất một dòng QC đạt với số lượng thực xuất lớn hơn 0.')
      return
    }

    const succeeded = await runAction(() => outboundApi.shipDelivery(delivery.deliveryId, {
      shippedByEmployeeId: null,
      lines,
    }))
    if (succeeded) setShipOpen(false)
  }

  return (
    <>
      <Modal
        className="outbound-detail-modal"
        description={delivery ? `${delivery.deliveryNumber} · ${delivery.salesOrderNumber} · ${statusText(delivery.status)}` : undefined}
        onClose={onClose}
        title="Chi tiết phiếu xuất"
        wide
      >
      {deliveryQuery.error ? <ErrorBanner message={deliveryQuery.error} onRetry={deliveryQuery.reload} /> : null}
      {error ? <ErrorBanner message={error} /> : null}
      {deliveryQuery.loading || !delivery ? <p>Đang tải phiếu xuất…</p> : (
        <div className="form-stack outbound-detail-body">
          <div className="outbound-detail-summary">
            <span>Khách hàng</span><strong>{delivery.customerName}</strong>
            <span>Kho</span><strong>{delivery.warehouseCode} — {delivery.warehouseName}</strong>
            <span>Trạng thái</span><strong><span className={`outbound-status outbound-status--${statusTone(delivery.status)}`}>{statusText(delivery.status)}</span></strong>
            {delivery.shippedAt ? <><span>Thời gian xuất</span><strong>{new Date(delivery.shippedAt).toLocaleString('vi-VN')}</strong></> : null}
          </div>
          <div className="table-scroll">
            <table className="data-table">
              <thead><tr><th>Sản phẩm</th><th>Lô</th><th className="outbound-quantity-column">Dự kiến</th><th className="outbound-quantity-column">Thực xuất</th></tr></thead>
              <tbody>
                {delivery.lines.map(line => (
                  <tr key={line.deliveryDetailId}>
                    <td><span className="table-main-cell"><strong>{line.sku}</strong><small>{line.productName}</small></span></td>
                    <td>{line.lotCode}</td>
                    <td className="outbound-quantity-column">{formatQuantity(line.quantity)} {line.unitCode}</td>
                    <td className={`outbound-quantity-column${line.actualShippedQuantity === null ? '' : ' actual'}`}>{line.actualShippedQuantity === null
                      ? '—'
                      : `${formatQuantity(line.actualShippedQuantity)} ${line.unitCode}`}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <section className="outbound-qc-panel">
            <h3>Kiểm tra chất lượng xuất</h3>
            {delivery.inspectionHistory.length === 0 ? <p>Chưa có kết quả QC.</p> : delivery.inspectionHistory.map(inspection => (
              <div className="outbound-qc-record" key={inspection.deliveryQualityInspectionId}>
                <p>
                  <strong>{inspection.inspectionNumber}</strong>
                  {' · '}
                  <span className={`outbound-status outbound-status--${statusTone(inspection.result)}`}>{statusText(inspection.result)}</span>
                  {' · '}{new Date(inspection.inspectedAt).toLocaleString('vi-VN')}
                </p>
                <ul>
                  {inspection.checks.map(check => (
                    <li key={check.deliveryQualityInspectionDetailId}>
                      {check.checkName}:{' '}
                      <span className={`outbound-status outbound-status--${statusTone(check.result)}`}>{statusText(check.result)}</span>
                      {check.note ? ` — ${check.note}` : ''}
                    </li>
                  ))}
                </ul>
              </div>
            ))}
          </section>
          <div className="modal-actions">
            {delivery.status === 'Draft' ? <PermissionButton className="btn btn-primary" disabled={busy} onClick={() => void runAction(() => outboundApi.prepareDelivery(delivery.deliveryId))} permissionCode="outbound.prepare" type="button">Bắt đầu soạn hàng</PermissionButton> : null}
            {delivery.status === 'Picking' ? (
              <>
                <PermissionButton className="btn btn-secondary" disabled={busy} onClick={() => setQualityOpen(true)} permissionCode="outbound.quality-inspection" type="button">Kiểm tra QC</PermissionButton>
                <PermissionButton
                  className="btn btn-primary"
                  disabled={busy || delivery.inspectionHistory.length === 0}
                  onClick={openShipDialog}
                  permissionCode="outbound.ship"
                  type="button"
                >
                  Ghi nhận thực xuất
                </PermissionButton>
                <PermissionButton className="btn btn-danger-ghost" disabled={busy} onClick={() => void runAction(() => outboundApi.cancelDelivery(delivery.deliveryId))} permissionCode="outbound.cancel" type="button">Hủy phiếu</PermissionButton>
              </>
            ) : null}
            {delivery.status === 'Shipped' ? <PermissionButton className="btn btn-primary" disabled={busy} onClick={() => void runAction(() => outboundApi.markDelivered(delivery.deliveryId))} permissionCode="outbound.delivered" type="button">Xác nhận đã giao</PermissionButton> : null}
            <button className="btn btn-secondary" disabled={busy} onClick={onClose} type="button">Đóng</button>
          </div>
        </div>
      )}
      </Modal>
      {qualityOpen && delivery ? (
        <DeliveryQualityInspectionDialog
          delivery={delivery}
          onClose={() => setQualityOpen(false)}
          onSaved={() => {
            setQualityOpen(false)
            deliveryQuery.reload()
            onChanged()
          }}
        />
      ) : null}
      {shipOpen && delivery ? (
        <Modal
          className="outbound-form-modal"
          description="Nhập số thực xuất theo từng dòng. Dòng QC không đạt phải để 0; lượng chưa xuất vẫn được giữ chỗ cho đơn."
          onClose={() => setShipOpen(false)}
          title="Xác nhận số lượng thực xuất"
          wide
        >
          <form className="form-stack" onSubmit={(event) => void submitShipment(event)}>
            {error ? <ErrorBanner message={error} /> : null}
            <div className="table-scroll">
              <table className="data-table">
                <thead><tr><th>Sản phẩm / lô</th><th>Dự kiến</th><th>QC mới nhất</th><th>Thực xuất</th></tr></thead>
                <tbody>
                  {delivery.lines.map(line => {
                    const checks = delivery.inspectionHistory[0]?.checks
                      .filter(check => check.deliveryDetailId === line.deliveryDetailId) ?? []
                    const passed = checks.length > 0 && checks.every(check => check.result === 'Pass')
                    const failed = checks.some(check => check.result === 'Fail')
                    return (
                      <tr key={line.deliveryDetailId}>
                        <td>{line.sku} · {line.lotCode}</td>
                        <td className="outbound-quantity-column">{formatQuantity(line.quantity)} {line.unitCode}</td>
                        <td>
                          <span className={`outbound-status outbound-status--${passed ? 'success' : failed ? 'danger' : 'warning'}`}>
                            {passed ? 'Đạt' : failed ? 'Không đạt' : 'Chờ xử lý'}
                          </span>
                        </td>
                        <td className="outbound-quantity-input">
                          <input
                            aria-label={`Số lượng thực xuất ${line.sku} ${line.lotCode}`}
                            max={line.quantity}
                            min="0"
                            onChange={event => setShipQuantities(current => ({
                              ...current,
                              [line.deliveryDetailId]: event.target.value,
                            }))}
                            step="0.001"
                            type="number"
                            value={shipQuantities[line.deliveryDetailId] ?? '0'}
                          />
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
            <div className="modal-actions">
              <button className="btn btn-secondary" disabled={busy} onClick={() => setShipOpen(false)} type="button">Hủy</button>
              <PermissionButton className="btn btn-primary" disabled={busy} permissionCode="outbound.ship" type="submit">{busy ? 'Đang ghi nhận…' : 'Xác nhận xuất kho'}</PermissionButton>
            </div>
          </form>
        </Modal>
      ) : null}
    </>
  )
}

function DeliveryQualityInspectionDialog({
  delivery,
  onClose,
  onSaved,
}: {
  delivery: OutboundDeliveryResponse
  onClose: () => void
  onSaved: () => void
}) {
  const latest = delivery.inspectionHistory[0]
  const [checks, setChecks] = useState<SaveOutboundDeliveryQualityCheckRequest[]>(() =>
    delivery.lines.map(line => {
      const current = latest?.checks.find(check => check.deliveryDetailId === line.deliveryDetailId)
      return {
        deliveryDetailId: line.deliveryDetailId,
        checkName: current?.checkName ?? 'Visual inspection',
        result: (current?.result as SaveOutboundDeliveryQualityCheckRequest['result'] | undefined) ?? 'Pending',
        note: current?.note ?? null,
      }
    }),
  )
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    if (checks.some(check => !check.checkName.trim())) {
      setError('Nhập nội dung QC cho từng dòng giao hàng.')
      return
    }

    setBusy(true)
    try {
      await outboundApi.saveDeliveryQualityInspection(delivery.deliveryId, {
        inspectorEmployeeId: null,
        note: null,
        checks: checks.map(check => ({ ...check, checkName: check.checkName.trim() })),
      })
      onSaved()
    } catch (reason) {
      setError(getErrorMessage(reason))
    } finally {
      setBusy(false)
    }
  }

  return (
    <Modal className="outbound-form-modal" description="Lịch sử từng lần QC được lưu riêng. Chỉ QC đạt mới cho phép xác nhận hàng rời kho." onClose={onClose} title="QC trước xuất kho" wide>
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        <div className="table-scroll">
          <table className="data-table">
            <thead><tr><th>Sản phẩm / lô</th><th>Nội dung QC</th><th>Kết quả</th></tr></thead>
            <tbody>
              {checks.map((check, index) => {
                const line = delivery.lines.find(item => item.deliveryDetailId === check.deliveryDetailId)
                return (
                  <tr key={check.deliveryDetailId}>
                    <td>{line?.sku} · {line?.lotCode}</td>
                    <td>
                      <input
                        aria-label={`Nội dung QC ${line?.sku ?? ''}`}
                        maxLength={120}
                        onChange={event => setChecks(current => current.map((item, itemIndex) =>
                          itemIndex === index ? { ...item, checkName: event.target.value } : item))}
                        required
                        value={check.checkName}
                      />
                    </td>
                    <td>
                      <select
                        aria-label={`Kết quả QC ${line?.sku ?? ''}`}
                        className={`outbound-qc-select outbound-status--${statusTone(check.result)}`}
                        onChange={event => setChecks(current => current.map((item, itemIndex) =>
                          itemIndex === index
                            ? { ...item, result: event.target.value as SaveOutboundDeliveryQualityCheckRequest['result'] }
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
          <button className="btn btn-secondary" disabled={busy} onClick={onClose} type="button">Hủy</button>
          <PermissionButton className="btn btn-primary" disabled={busy || checks.length === 0} permissionCode="outbound.quality-inspection" type="submit">
            {busy ? 'Đang lưu…' : 'Lưu kết quả QC'}
          </PermissionButton>
        </div>
      </form>
    </Modal>
  )
}

function OutboundPage() {
  const [tab, setTab] = useState<OutboundTab>('orders')
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState('')
  const [page, setPage] = useState(1)
  const [createOpen, setCreateOpen] = useState(false)
  const [orderId, setOrderId] = useState<number | null>(null)
  const [deliveryId, setDeliveryId] = useState<number | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const optionsQuery = useApiQuery<OutboundOptionsResponse>(outboundRoutes.options)
  const options = optionsQuery.data ?? EMPTY_OPTIONS
  const listPath = queryPath(
    tab === 'orders' ? outboundRoutes.orders : outboundRoutes.deliveries,
    { search: search.trim(), status: status || undefined, page, pageSize: 25 },
  )
  const ordersQuery = useApiQuery<{ items: OutboundOrderListItemResponse[]; page: number; pageSize: number; totalCount: number }>(
    tab === 'orders' ? listPath : null,
  )
  const deliveriesQuery = useApiQuery<{ items: OutboundDeliveryListItemResponse[]; page: number; pageSize: number; totalCount: number }>(
    tab === 'deliveries' ? listPath : null,
  )
  const orders = ordersQuery.data?.items ?? EMPTY_ORDERS
  const deliveries = deliveriesQuery.data?.items ?? EMPTY_DELIVERIES
  const totalCount = tab === 'orders'
    ? ordersQuery.data?.totalCount ?? 0
    : deliveriesQuery.data?.totalCount ?? 0
  const pageCount = Math.max(1, Math.ceil(totalCount / 25))
  const orderColumns = useMemo(() => [
    { key: 'order', title: 'Đơn bán hàng', render: (row: OutboundOrderListItemResponse) => <span className="table-main-cell"><strong>{row.salesOrderNumber}</strong><small>{row.customerCode} — {row.customerName}</small></span> },
    { key: 'date', title: 'Ngày tạo', render: (row: OutboundOrderListItemResponse) => new Date(row.orderDate).toLocaleDateString('vi-VN') },
    { key: 'lines', title: 'Dòng hàng', align: 'right' as const, render: (row: OutboundOrderListItemResponse) => row.lineCount },
    { key: 'deliveries', title: 'Phiếu xuất', align: 'right' as const, render: (row: OutboundOrderListItemResponse) => row.deliveryCount },
    { key: 'status', title: 'Trạng thái', render: (row: OutboundOrderListItemResponse) => <span className={`outbound-status outbound-status--${statusTone(row.status)}`}>{statusText(row.status)}</span> },
    { key: 'actions', title: '', align: 'right' as const, render: (row: OutboundOrderListItemResponse) => <button className="btn btn-link btn-small outbound-row-action" onClick={() => setOrderId(row.salesOrderId)} type="button">Chi tiết</button> },
  ], [])
  const deliveryColumns = useMemo(() => [
    { key: 'delivery', title: 'Phiếu xuất', render: (row: OutboundDeliveryListItemResponse) => <span className="table-main-cell"><strong>{row.deliveryNumber}</strong><small>{row.warehouseCode} — {row.warehouseName}</small></span> },
    { key: 'planned', title: 'Ngày dự kiến', render: (row: OutboundDeliveryListItemResponse) => row.plannedAt ? new Date(row.plannedAt).toLocaleDateString('vi-VN') : '—' },
    { key: 'lines', title: 'Dòng hàng', align: 'right' as const, render: (row: OutboundDeliveryListItemResponse) => row.lineCount },
    { key: 'status', title: 'Trạng thái', render: (row: OutboundDeliveryListItemResponse) => <span className={`outbound-status outbound-status--${statusTone(row.status)}`}>{statusText(row.status)}</span> },
    { key: 'actions', title: '', align: 'right' as const, render: (row: OutboundDeliveryListItemResponse) => <button className="btn btn-link btn-small outbound-row-action" onClick={() => setDeliveryId(row.deliveryId)} type="button">Chi tiết</button> },
  ], [])
  const listError = tab === 'orders' ? ordersQuery.error : deliveriesQuery.error
  const listLoading = tab === 'orders' ? ordersQuery.loading : deliveriesQuery.loading

  function refresh() {
    if (tab === 'orders') ordersQuery.reload()
    else deliveriesQuery.reload()
  }

  return (
    <div className="dashboard-page outbound-page">
      <header className="dashboard-hero">
        <div className="dashboard-hero-copy">
          <span className="dashboard-hero-eyebrow">COMMERCIAL WMS · OUTBOUND</span>
          <h1>Xuất hàng</h1>
          <p>Điều phối đơn bán, giữ hàng, kiểm tra chất lượng và giao hàng.</p>
        </div>
        <div className="outbound-hero-tools">
          <div className={`dashboard-sync-state${listError ? ' has-error' : ''}`} role="status">
            <span className="dashboard-sync-dot" />
            <span>
              <strong>{listLoading ? 'Đang đồng bộ' : listError ? 'Cần kiểm tra kết nối' : 'Dữ liệu đã đồng bộ'}</strong>
              <small>{listError ? 'Danh sách chưa tải được' : 'Dữ liệu lấy trực tiếp từ API'}</small>
            </span>
          </div>
          {tab === 'orders' ? (
            <div className="outbound-hero-actions">
              <Link className="btn btn-secondary" to="/customers">Khách hàng</Link>
              <PermissionButton className="btn btn-primary" disabled={optionsQuery.loading || options.customers.length === 0} onClick={() => setCreateOpen(true)} permissionCode="outbound.create" type="button">
                + Tạo đơn
              </PermissionButton>
            </div>
          ) : null}
        </div>
      </header>
      {notice ? <NoticeBanner message={notice} onDismiss={() => setNotice(null)} /> : null}
      {optionsQuery.error ? <ErrorBanner message={optionsQuery.error} onRetry={optionsQuery.reload} /> : null}
      {listError ? <ErrorBanner message={listError} onRetry={refresh} /> : null}
      <section aria-label="Danh sách đơn xuất hàng" className="dashboard-panel outbound-list-panel">
        <div className="dashboard-panel-heading outbound-list-panel-heading">
          <div>
            <span className="dashboard-section-eyebrow">FULFILLMENT WORKSPACE</span>
            <h2>{tab === 'orders' ? 'Đơn bán hàng' : 'Phiếu xuất kho'}</h2>
            <p>
              {listLoading
                ? 'Đang tải danh sách…'
                : listError
                  ? 'Không thể tải dữ liệu từ máy chủ.'
                  : <><strong>{totalCount.toLocaleString('vi-VN')}</strong> chứng từ trong kết quả hiện tại</>}
            </p>
          </div>
          <span className="outbound-result-count" aria-live="polite">
            Trang <strong>{page}</strong> / {pageCount}
          </span>
        </div>
        <div className="outbound-list-tabs" role="tablist" aria-label="Loại chứng từ xuất hàng">
          <button aria-selected={tab === 'orders'} className={tab === 'orders' ? 'outbound-list-tab active' : 'outbound-list-tab'} onClick={() => { setTab('orders'); setPage(1) }} role="tab" type="button">
            Đơn bán hàng
          </button>
          <button aria-selected={tab === 'deliveries'} className={tab === 'deliveries' ? 'outbound-list-tab active' : 'outbound-list-tab'} onClick={() => { setTab('deliveries'); setPage(1) }} role="tab" type="button">
            Phiếu xuất kho
          </button>
        </div>
        <div className="outbound-list-toolbar">
          <div className="outbound-list-filters">
            <label className="outbound-search">
              <span aria-hidden="true">⌕</span>
              <input
                aria-label={tab === 'orders' ? 'Tìm mã đơn hoặc khách hàng' : 'Tìm mã phiếu xuất'}
                onChange={(event) => { setSearch(event.target.value); setPage(1) }}
                placeholder={tab === 'orders' ? 'Tìm mã đơn, khách hàng…' : 'Tìm mã phiếu…'}
                value={search}
              />
            </label>
            <select
              aria-label="Lọc theo trạng thái"
              className="outbound-status-filter"
              onChange={(event) => { setStatus(event.target.value); setPage(1) }}
              value={status}
            >
              <option value="">Tất cả trạng thái</option>
              {(tab === 'orders'
                ? [['Draft', 'Nháp'], ['Approved', 'Đã duyệt'], ['Confirmed', 'Đã giữ chỗ'], ['PartiallyDelivered', 'Giao một phần'], ['Delivered', 'Đã xuất đủ'], ['Cancelled', 'Đã hủy']]
                : [['Draft', 'Nháp'], ['Picking', 'Đang soạn hàng'], ['Shipped', 'Đã xuất kho'], ['Delivered', 'Đã giao'], ['Failed', 'Giao thất bại'], ['Cancelled', 'Đã hủy']])
                .map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
          </div>
        </div>
        {tab === 'orders' ? (
          <DataTable
            columns={orderColumns}
            emptyMessage="Chưa có đơn bán hàng phù hợp."
            getKey={row => row.salesOrderId}
            loading={ordersQuery.loading}
            rows={orders}
          />
        ) : (
          <DataTable
            columns={deliveryColumns}
            emptyMessage="Chưa có phiếu xuất phù hợp."
            getKey={row => row.deliveryId}
            loading={deliveriesQuery.loading}
            rows={deliveries}
          />
        )}
        <div className="outbound-pagination">
          <span>{totalCount.toLocaleString('vi-VN')} kết quả</span>
          <div>
            <button className="btn btn-secondary btn-small" disabled={page <= 1} onClick={() => setPage(current => current - 1)} type="button">Trước</button>
            <button className="btn btn-secondary btn-small" disabled={page >= pageCount} onClick={() => setPage(current => current + 1)} type="button">Sau</button>
          </div>
        </div>
      </section>
      {createOpen ? (
        <CreateOrderDialog
          onClose={() => setCreateOpen(false)}
          onSaved={(order) => {
            setCreateOpen(false)
            setOrderId(order.salesOrderId)
            setNotice(`Đã tạo đơn nháp ${order.salesOrderNumber}.`)
            refresh()
          }}
          options={options}
        />
      ) : null}
      {orderId !== null ? (
        <OrderDialog
          key={orderId}
          onChanged={refresh}
          onClose={() => setOrderId(null)}
          onOpenDelivery={(id) => { setOrderId(null); setDeliveryId(id) }}
          options={options}
          orderId={orderId}
        />
      ) : null}
      {deliveryId !== null ? (
        <DeliveryDialog
          key={deliveryId}
          deliveryId={deliveryId}
          onChanged={refresh}
          onClose={() => setDeliveryId(null)}
        />
      ) : null}
    </div>
  )
}

export default OutboundPage
