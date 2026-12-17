import { useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import {
  DataTable,
  ErrorBanner,
  Icon,
  Modal,
  NoticeBanner,
  PageHeading,
} from '../components/Ui'
import { useApiQuery } from '../hooks/useApiQuery'
import { getErrorMessage } from '../services/apiClient'
import { externalDispatchApi, externalDispatchRoutes } from '../services/externalDispatchApi'
import { outboundRoutes } from '../services/outboundApi'
import type {
  ExternalDispatchCreateLineRequest,
  ExternalDispatchCreateRequest,
  ExternalDispatchListItemResponse,
  ExternalDispatchResponse,
  OutboundAvailableStockResponse,
  OutboundOptionsResponse,
  OutboundProductOptionResponse,
} from '../types/contracts'
import type { AuthenticatedUserResponse } from './LoginPage'
import './ExternalDispatchPage.css'

const EMPTY_DISPATCHES: ExternalDispatchListItemResponse[] = []
const EMPTY_OPTIONS: OutboundOptionsResponse = {
  customers: [],
  currencies: [],
  products: [],
  warehouses: [],
  employees: [],
}
const EMPTY_STOCK: OutboundAvailableStockResponse[] = []

interface DraftLine {
  key: number
  productId: number
  unitId: number
  lotId: number
  binId: number
  quantity: string
}

function statusLabel(status: string) {
  return ({
    Draft: 'Nháp',
    Approved: 'Đã duyệt',
    Picking: 'Đang soạn hàng',
    Shipped: 'Đã xuất kho',
    Delivered: 'Đã giao',
    Cancelled: 'Đã hủy',
  } as Record<string, string>)[status] ?? status
}

function statusTone(status: string) {
  return ({
    Draft: 'draft',
    Approved: 'approved',
    Picking: 'picking',
    Shipped: 'shipped',
    Delivered: 'delivered',
    Cancelled: 'cancelled',
  } as Record<string, string>)[status] ?? 'draft'
}

function formatQuantity(quantity: number) {
  return new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 3 }).format(quantity)
}

function DispatchLineEditor({
  line,
  warehouseId,
  products,
  onChange,
  onRemove,
  canRemove,
}: {
  line: DraftLine
  warehouseId: number
  products: OutboundProductOptionResponse[]
  onChange: (line: DraftLine) => void
  onRemove: () => void
  canRemove: boolean
}) {
  const product = products.find(item => item.productId === line.productId)
  const stockPath = warehouseId > 0 && line.productId > 0 && line.unitId > 0
    ? outboundRoutes.availability(warehouseId, line.productId, line.unitId)
    : null
  const stockQuery = useApiQuery<OutboundAvailableStockResponse[]>(stockPath)
  const stock = stockQuery.data ?? EMPTY_STOCK

  function chooseProduct(productId: number) {
    const selected = products.find(item => item.productId === productId)
    onChange({
      ...line,
      productId,
      unitId: selected?.units[0]?.unitId ?? 0,
      lotId: 0,
      binId: 0,
    })
  }

  return (
    <div className="external-dispatch-line-card">
      <div className="external-dispatch-line-heading">
        <span>Dòng hàng</span>
        {canRemove ? (
          <button className="btn btn-secondary btn-small" onClick={onRemove} type="button">Xóa dòng</button>
        ) : null}
      </div>
      <div className="external-dispatch-line-grid">
        <label className="form-field">
          <span>Sản phẩm <b>*</b></span>
          <select
            onChange={event => chooseProduct(Number(event.target.value))}
            required
            value={line.productId || ''}
          >
            <option value="">Chọn sản phẩm</option>
            {products.map(item => (
              <option key={item.productId} value={item.productId}>{item.sku} — {item.productName}</option>
            ))}
          </select>
        </label>
        <label className="form-field">
          <span>Đơn vị <b>*</b></span>
          <select
            onChange={event => onChange({
              ...line,
              unitId: Number(event.target.value),
              lotId: 0,
              binId: 0,
            })}
            required
            value={line.unitId || ''}
          >
            <option value="">Chọn đơn vị</option>
            {product?.units.map(unit => (
              <option key={unit.unitId} value={unit.unitId}>{unit.unitCode} — {unit.unitName}</option>
            ))}
          </select>
        </label>
        <label className="form-field">
          <span>Lô / vị trí <b>*</b></span>
          <select
            disabled={stockQuery.loading || stock.length === 0}
            onChange={event => {
              const [lotId, binId] = event.target.value.split(':').map(Number)
              onChange({ ...line, lotId: lotId || 0, binId: binId || 0 })
            }}
            required
            value={line.lotId > 0 && line.binId > 0 ? `${line.lotId}:${line.binId}` : ''}
          >
            <option value="">{stockQuery.loading ? 'Đang tải tồn khả dụng…' : 'Chọn lô và vị trí'}</option>
            {stock.map(item => (
              <option key={`${item.lotId}:${item.binId}`} value={`${item.lotId}:${item.binId}`}>
                {item.lotCode} · {item.locationCode}/{item.binCode} · khả dụng {formatQuantity(item.quantityAvailableInOrderUnit)} {product?.units.find(unit => unit.unitId === line.unitId)?.unitCode}
              </option>
            ))}
          </select>
          {stockQuery.error ? <small role="alert">{stockQuery.error}</small> : null}
        </label>
        <label className="form-field">
          <span>Số lượng <b>*</b></span>
          <input
            max="999999999999999.999"
            min="0.001"
            onChange={event => onChange({ ...line, quantity: event.target.value })}
            required
            step="0.001"
            type="number"
            value={line.quantity}
          />
        </label>
      </div>
    </div>
  )
}

function CreateExternalDispatchDialog({
  options,
  onClose,
  onSaved,
}: {
  options: OutboundOptionsResponse
  onClose: () => void
  onSaved: (dispatch: ExternalDispatchResponse) => void
}) {
  const [warehouseId, setWarehouseId] = useState(options.warehouses[0]?.warehouseId ?? 0)
  const [recipientName, setRecipientName] = useState('')
  const [recipientAddress, setRecipientAddress] = useState('')
  const [reason, setReason] = useState('')
  const [lines, setLines] = useState<DraftLine[]>([
    {
      key: 1,
      productId: options.products[0]?.productId ?? 0,
      unitId: options.products[0]?.units[0]?.unitId ?? 0,
      lotId: 0,
      binId: 0,
      quantity: '',
    },
  ])
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  function updateLine(key: number, updated: DraftLine) {
    setLines(current => current.map(line => line.key === key ? updated : line))
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    const requestLines: ExternalDispatchCreateLineRequest[] = lines.map(line => ({
      productId: line.productId,
      unitId: line.unitId,
      lotId: line.lotId,
      binId: line.binId,
      plannedQuantity: Number(line.quantity),
    }))
    if (warehouseId <= 0 || requestLines.some(line =>
      line.productId <= 0 || line.unitId <= 0 || line.lotId <= 0 || line.binId <= 0
      || !Number.isFinite(line.plannedQuantity) || line.plannedQuantity <= 0
      || Math.round(line.plannedQuantity * 1000) !== line.plannedQuantity * 1000)) {
      setError('Kiểm tra kho, lô/vị trí và số lượng của từng dòng.')
      return
    }

    const request: ExternalDispatchCreateRequest = {
      warehouseId,
      recipientName: recipientName.trim(),
      recipientAddress: recipientAddress.trim(),
      reason: reason.trim(),
      lines: requestLines,
    }
    setSaving(true)
    try {
      onSaved(await externalDispatchApi.create(request))
    } catch (reason) {
      setError(getErrorMessage(reason))
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal
      description="Tạo phiếu nháp; tồn kho chỉ được giữ khi bắt đầu soạn hàng sau khi Admin duyệt."
      onClose={onClose}
      title="Tạo phiếu xuất ngoài"
      wide
    >
      <form className="form-stack external-dispatch-create-form" onSubmit={event => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        <fieldset className="external-dispatch-form-section">
          <legend>Thông tin phiếu</legend>
          <div className="external-dispatch-form-grid">
            <label className="form-field">
              <span>Kho xuất <b>*</b></span>
              <select onChange={event => setWarehouseId(Number(event.target.value))} required value={warehouseId || ''}>
                <option value="">Chọn kho</option>
                {options.warehouses.map(item => (
                  <option key={item.warehouseId} value={item.warehouseId}>{item.warehouseCode} — {item.warehouseName}</option>
                ))}
              </select>
            </label>
            <label className="form-field">
              <span>Người nhận <b>*</b></span>
              <input maxLength={120} onChange={event => setRecipientName(event.target.value)} required value={recipientName} />
            </label>
            <label className="form-field">
              <span>Địa chỉ nhận <b>*</b></span>
              <input maxLength={300} onChange={event => setRecipientAddress(event.target.value)} required value={recipientAddress} />
            </label>
            <label className="form-field">
              <span>Lý do xuất <b>*</b></span>
              <input maxLength={500} onChange={event => setReason(event.target.value)} required value={reason} />
            </label>
          </div>
        </fieldset>
        <div className="external-dispatch-lines-heading">
          <div>
            <span>DỮ LIỆU XUẤT</span>
            <strong>Hàng xuất theo lô / vị trí</strong>
          </div>
          <button
            className="btn btn-secondary btn-small"
            disabled={lines.length >= 200}
            onClick={() => setLines(current => [...current, {
              key: Math.max(...current.map(item => item.key), 0) + 1,
              productId: options.products[0]?.productId ?? 0,
              unitId: options.products[0]?.units[0]?.unitId ?? 0,
              lotId: 0,
              binId: 0,
              quantity: '',
            }])}
            type="button"
          >
            + Thêm dòng
          </button>
        </div>
        {lines.map(line => (
          <DispatchLineEditor
            canRemove={lines.length > 1}
            key={line.key}
            line={line}
            onChange={updated => updateLine(line.key, updated)}
            onRemove={() => setLines(current => current.filter(item => item.key !== line.key))}
            products={options.products}
            warehouseId={warehouseId}
          />
        ))}
        <div className="modal-actions">
          <button className="btn btn-secondary" onClick={onClose} type="button">Đóng</button>
          <button className="btn btn-primary" disabled={saving || options.products.length === 0} type="submit">
            {saving ? 'Đang lưu…' : 'Tạo phiếu nháp'}
          </button>
        </div>
      </form>
    </Modal>
  )
}

function ExternalDispatchDetailDialog({
  id,
  isAdmin,
  canInspect,
  onClose,
  onChanged,
}: {
  id: number
  isAdmin: boolean
  canInspect: boolean
  onClose: () => void
  onChanged: () => void
}) {
  const query = useApiQuery<ExternalDispatchResponse>(externalDispatchRoutes.dispatch(id))
  const dispatch = query.data
  const [qcResults, setQcResults] = useState<Record<number, 'Pass' | 'Fail'>>({})
  const [qcQuantities, setQcQuantities] = useState<Record<number, string>>({})
  const [shipmentQuantities, setShipmentQuantities] = useState<Record<number, string>>({})
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  async function perform(action: () => Promise<ExternalDispatchResponse>, success: string) {
    setError(null)
    setBusy(true)
    try {
      await action()
      query.reload()
      onChanged()
      setError(null)
      setMessage(success)
    } catch (reason) {
      setError(getErrorMessage(reason))
    } finally {
      setBusy(false)
    }
  }

  const [message, setMessage] = useState<string | null>(null)
  const latestInspection = dispatch?.inspectionHistory[0]

  async function saveInspection() {
    if (!dispatch) return
    const invalidQuantity = dispatch.lines.some(line => {
      const result = qcResults[line.externalDispatchDetailId] ?? 'Pass'
      const quantity = Number(qcQuantities[line.externalDispatchDetailId] ?? line.plannedQuantity)
      return !Number.isFinite(quantity)
        || quantity < 0
        || quantity > line.plannedQuantity
        || Math.round(quantity * 1000) !== quantity * 1000
        || (result === 'Pass' && quantity <= 0)
        || (result === 'Fail' && quantity !== 0)
    })
    if (invalidQuantity) {
      setError('Lượng QC đạt phải dương, không vượt lượng dự kiến; dòng không đạt phải có lượng đạt bằng 0.')
      return
    }

    await perform(
      () => externalDispatchApi.saveQualityInspection(id, {
        inspectorEmployeeId: null,
        note: null,
        checks: dispatch.lines.map(line => ({
          externalDispatchDetailId: line.externalDispatchDetailId,
          checkName: 'Kiểm tra ngoại quan',
          result: qcResults[line.externalDispatchDetailId] ?? 'Pass',
          qcPassedQuantity: (qcResults[line.externalDispatchDetailId] ?? 'Pass') === 'Pass'
            ? Number(qcQuantities[line.externalDispatchDetailId] ?? line.plannedQuantity)
            : 0,
          note: null,
        })),
      }),
      'Đã lưu một lần kiểm tra QC mới.',
    )
  }

  function getShipmentQuantity(lineId: number, defaultValue: number) {
    const value = shipmentQuantities[lineId]
    return value === undefined ? String(defaultValue) : value
  }

  return (
    <Modal
      description={dispatch ? `${dispatch.dispatchNumber} · ${dispatch.warehouseCode} — ${dispatch.warehouseName}` : 'Đang tải dữ liệu'}
      onClose={onClose}
      title="Chi tiết phiếu xuất ngoài"
      wide
    >
      {query.error ? <ErrorBanner message={query.error} onRetry={query.reload} /> : null}
      {error ? <ErrorBanner message={error} /> : null}
      {message ? <NoticeBanner message={message} onDismiss={() => setMessage(null)} /> : null}
      {dispatch ? (
        <div className="form-stack external-dispatch-detail">
          <section className="external-dispatch-detail-header">
            <div>
              <span className="external-dispatch-detail-code">{dispatch.dispatchNumber}</span>
              <h3>{dispatch.recipientName}</h3>
              <p>{dispatch.recipientAddress}</p>
            </div>
            <span className={`external-dispatch-status external-dispatch-status-${statusTone(dispatch.status)}`}>
              {statusLabel(dispatch.status)}
            </span>
          </section>
          <dl className="external-dispatch-detail-facts">
            <div><dt>Kho xuất</dt><dd>{dispatch.warehouseCode} — {dispatch.warehouseName}</dd></div>
            <div><dt>Ngày tạo</dt><dd>{new Date(dispatch.createdAt).toLocaleString('vi-VN')}</dd></div>
            <div><dt>Lý do xuất</dt><dd>{dispatch.reason}</dd></div>
            <div><dt>Người nhận</dt><dd>{dispatch.recipientName}</dd></div>
          </dl>
          <section className="external-dispatch-detail-lines">
            <div className="external-dispatch-detail-section-heading">
              <div>
                <span>DÒNG HÀNG</span>
                <strong>Danh mục xuất kho</strong>
              </div>
              <span>{dispatch.lines.length} dòng</span>
            </div>
            <div className="external-dispatch-detail-table">
              <DataTable
                columns={[
                  { key: 'product', title: 'Sản phẩm', render: line => <span className="table-main-cell"><strong>{line.sku}</strong><small>{line.productName}</small></span> },
                  { key: 'lot', title: 'Lô / vị trí', render: line => `${line.lotCode} · ${line.binCode}` },
                  {
                    key: 'quantity',
                    title: 'Dự kiến / QC đạt / thực xuất',
                    align: 'right',
                    render: line => `${formatQuantity(line.plannedQuantity)} / ${formatQuantity(line.qcPassedQuantity ?? 0)} / ${line.actualShippedQuantity === null ? '—' : formatQuantity(line.actualShippedQuantity)} ${line.unitCode}`,
                  },
                ]}
                emptyMessage="Phiếu chưa có dòng hàng."
                getKey={line => line.externalDispatchDetailId}
                loading={false}
                rows={dispatch.lines}
              />
            </div>
          </section>
          {dispatch.inspectionHistory.length > 0 ? (
            <section className="external-dispatch-history">
              <div className="external-dispatch-detail-section-heading">
                <div>
                  <span>QC</span>
                  <strong>Lịch sử kiểm tra chất lượng</strong>
                </div>
                <span>{dispatch.inspectionHistory.length} lần</span>
              </div>
              {dispatch.inspectionHistory.map(inspection => (
                <div className="external-dispatch-history-record" key={inspection.externalDispatchQualityInspectionId}>
                  <div>
                    <strong>{inspection.inspectionNumber}</strong>
                    <span className={inspection.result === 'Pass' ? 'is-pass' : 'is-fail'}>{inspection.result === 'Pass' ? 'Đạt' : 'Không đạt'}</span>
                    <small>{new Date(inspection.inspectedAt).toLocaleString('vi-VN')}</small>
                  </div>
                  <ul>
                    {inspection.checks.map(check => (
                      <li key={check.externalDispatchQualityInspectionDetailId}>
                        {check.checkName}: {check.result} · đạt {formatQuantity(check.qcPassedQuantity ?? 0)}{check.note ? ` — ${check.note}` : ''}
                      </li>
                    ))}
                  </ul>
                </div>
              ))}
            </section>
          ) : null}
          {dispatch.status === 'Picking' ? (
            <section className="external-dispatch-qc-panel">
              <div className="external-dispatch-detail-section-heading">
                <div>
                  <span>KIỂM TRA CHẤT LƯỢNG</span>
                  <strong>QC theo dòng</strong>
                </div>
              </div>
              <p>Lượng QC đạt độc lập với lượng dự kiến; chỉ lượng đã qua kiểm tra mới đủ điều kiện xuất kho.</p>
              <div className="external-dispatch-qc-list">
                {dispatch.lines.map(line => {
                  const result = qcResults[line.externalDispatchDetailId] ?? 'Pass'
                  return (
                    <div className="external-dispatch-qc-row" key={line.externalDispatchDetailId}>
                      <div>
                        <strong>{line.sku}</strong>
                        <span>{line.lotCode}/{line.binCode} · Kế hoạch {formatQuantity(line.plannedQuantity)} {line.unitCode}</span>
                      </div>
                      <label className="form-field">
                        <span>Kết quả QC</span>
                        <select
                          onChange={event => {
                            const nextResult = event.target.value as 'Pass' | 'Fail'
                            setQcResults(current => ({
                              ...current,
                              [line.externalDispatchDetailId]: nextResult,
                            }))
                            setQcQuantities(current => ({
                              ...current,
                              [line.externalDispatchDetailId]: nextResult === 'Pass'
                                ? String(line.plannedQuantity)
                                : '0',
                            }))
                          }}
                          value={result}
                        >
                          <option value="Pass">Đạt</option>
                          <option value="Fail">Không đạt</option>
                        </select>
                      </label>
                      <label className="form-field">
                        <span>Lượng QC đạt</span>
                        <input
                          max={result === 'Pass' ? line.plannedQuantity : 0}
                          min="0"
                          onChange={event => setQcQuantities(current => ({
                            ...current,
                            [line.externalDispatchDetailId]: event.target.value,
                          }))}
                          step="0.001"
                          type="number"
                          value={qcQuantities[line.externalDispatchDetailId] ?? String(result === 'Pass' ? line.plannedQuantity : 0)}
                        />
                      </label>
                    </div>
                  )
                })}
              </div>
              <button className="btn btn-secondary" disabled={busy || !canInspect} onClick={() => void saveInspection()} type="button">
                Lưu lần kiểm tra QC
              </button>
            </section>
          ) : null}
          {dispatch.status === 'Picking' && latestInspection ? (
            <section className="external-dispatch-shipment-panel">
              <div className="external-dispatch-detail-section-heading">
                <div>
                  <span>XÁC NHẬN THỰC TẾ</span>
                  <strong>Số lượng thực xuất</strong>
                </div>
              </div>
              <p>Không được xuất vượt lượng QC đạt; phần giữ chỗ chưa xuất sẽ được giải phóng.</p>
              <div className="external-dispatch-shipment-list">
                {dispatch.lines.map(line => (
                  <label className="form-field" key={line.externalDispatchDetailId}>
                    <span>{line.sku} · {line.lotCode}/{line.binCode} · kế hoạch {formatQuantity(line.plannedQuantity)} · QC đạt {formatQuantity(line.qcPassedQuantity ?? 0)} {line.unitCode}</span>
                    <input
                      max={line.qcPassedQuantity ?? 0}
                      min="0"
                      onChange={event => setShipmentQuantities(current => ({
                        ...current,
                        [line.externalDispatchDetailId]: event.target.value,
                      }))}
                      step="0.001"
                      type="number"
                      value={getShipmentQuantity(line.externalDispatchDetailId, line.qcPassedQuantity ?? 0)}
                    />
                  </label>
                ))}
              </div>
            </section>
          ) : null}
          <div className="external-dispatch-detail-actions">
            {dispatch.status === 'Draft' && isAdmin ? (
              <button className="btn btn-primary" disabled={busy} onClick={() => void perform(
                () => externalDispatchApi.approve(id), 'Đã duyệt phiếu xuất.',
              )} type="button">Admin duyệt</button>
            ) : null}
            {dispatch.status === 'Approved' ? (
              <button className="btn btn-primary" disabled={busy} onClick={() => void perform(
                () => externalDispatchApi.startPicking(id), 'Đã giữ hàng và chuyển sang soạn hàng.',
              )} type="button">Bắt đầu soạn hàng</button>
            ) : null}
            {dispatch.status === 'Picking' ? (
              <button className="btn btn-primary" disabled={busy || !latestInspection || !dispatch.lines.some(line => Number(getShipmentQuantity(line.externalDispatchDetailId, line.qcPassedQuantity ?? 0)) > 0)} onClick={() => void perform(
                () => externalDispatchApi.ship(id, {
                  lines: dispatch.lines.map(line => ({
                    externalDispatchDetailId: line.externalDispatchDetailId,
                    actualShippedQuantity: Number(getShipmentQuantity(line.externalDispatchDetailId, line.qcPassedQuantity ?? 0)),
                  })),
                }), 'Đã ghi số lượng thực xuất; chỉ lượng này được ghi Issue.',
              )} type="button">Xác nhận đã xuất kho</button>
            ) : null}
            {dispatch.status === 'Shipped' ? (
              <button className="btn btn-primary" disabled={busy} onClick={() => void perform(
                () => externalDispatchApi.markDelivered(id), 'Đã cập nhật trạng thái giao hàng.',
              )} type="button">Xác nhận đã giao</button>
            ) : null}
            {['Draft', 'Approved', 'Picking'].includes(dispatch.status) ? (
              <button className="btn btn-secondary" disabled={busy} onClick={() => void perform(
                () => externalDispatchApi.cancel(id), 'Đã hủy phiếu và giải phóng lượng giữ chỗ.',
              )} type="button">Hủy phiếu</button>
            ) : null}
          </div>
        </div>
      ) : query.loading ? <p>Đang tải phiếu xuất…</p> : null}
    </Modal>
  )
}

function ExternalDispatchPage({ user }: { user: AuthenticatedUserResponse }) {
  const [status, setStatus] = useState('')
  const [search, setSearch] = useState('')
  const [createOpen, setCreateOpen] = useState(false)
  const [selectedId, setSelectedId] = useState<number | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const optionsQuery = useApiQuery<OutboundOptionsResponse>(outboundRoutes.options)
  const listPath = `${externalDispatchRoutes.dispatches}${status ? `?status=${encodeURIComponent(status)}` : ''}`
  const listQuery = useApiQuery<ExternalDispatchListItemResponse[]>(listPath)
  const options = optionsQuery.data ?? EMPTY_OPTIONS
  const rows = listQuery.data ?? EMPTY_DISPATCHES
  const filteredRows = useMemo(() => {
    const normalized = search.trim().toLocaleLowerCase('vi')
    if (!normalized) return rows
    return rows.filter(row =>
      row.dispatchNumber.toLocaleLowerCase('vi').includes(normalized)
      || row.warehouseCode.toLocaleLowerCase('vi').includes(normalized)
      || row.recipientName.toLocaleLowerCase('vi').includes(normalized))
  }, [rows, search])
  const isAdmin = user.roles.includes('Admin')
  const canInspect = isAdmin || user.warehouseScopes.some(scope =>
    scope.assignmentRole === 'QualityControl' || scope.assignmentRole === 'Manager')
  const dispatchesByStatus = (wanted: string[]) =>
    rows.filter((row) => wanted.includes(row.status)).length

  const columns = useMemo(() => [
    {
      key: 'dispatch',
      title: 'Phiếu xuất ngoài',
      render: (row: ExternalDispatchListItemResponse) => (
        <span className="external-dispatch-table-name">
          <strong>{row.dispatchNumber}</strong>
          <small>{row.recipientName}</small>
        </span>
      ),
    },
    { key: 'warehouse', title: 'Kho xuất', render: (row: ExternalDispatchListItemResponse) => <span className="external-dispatch-warehouse-code">{row.warehouseCode}</span> },
    { key: 'recipient', title: 'Người nhận', render: (row: ExternalDispatchListItemResponse) => row.recipientName },
    { key: 'created', title: 'Ngày tạo', render: (row: ExternalDispatchListItemResponse) => new Date(row.createdAt).toLocaleDateString('vi-VN') },
    { key: 'lines', title: 'Dòng hàng', align: 'right' as const, render: (row: ExternalDispatchListItemResponse) => row.lineCount },
    { key: 'status', title: 'Trạng thái', render: (row: ExternalDispatchListItemResponse) => (
      <span className={`external-dispatch-status external-dispatch-status-${statusTone(row.status)}`}>
        {statusLabel(row.status)}
      </span>
    ) },
    { key: 'actions', title: 'Thao tác', align: 'right' as const, render: (row: ExternalDispatchListItemResponse) => (
      <button className="btn btn-secondary btn-small" onClick={() => setSelectedId(row.externalDispatchId)} type="button">Chi tiết</button>
    ) },
  ], [])

  return (
    <div className="wms-page external-dispatch-page">
      <PageHeading
        action={<button className="btn btn-primary" disabled={optionsQuery.loading || options.warehouses.length === 0 || options.products.length === 0} onClick={() => setCreateOpen(true)} type="button">+ Tạo phiếu xuất ngoài</button>}
        description="Xuất ngoài được Admin duyệt, giữ hàng khi soạn, kiểm tra QC độc lập và chỉ ghi Issue khi xác nhận hàng rời kho."
        eyebrow="Nghiệp vụ kho"
        title="Xuất hàng ngoài"
      />
      <section aria-label="Luồng xuất hàng ngoài" className="external-dispatch-workflow">
        <div className="external-dispatch-workflow-heading">
          <span><Icon name="external" size={20} /></span>
          <div><strong>Xuất hàng có kiểm soát</strong><small>Chỉ ghi giảm tồn sau khi xác nhận hàng thực rời kho.</small></div>
        </div>
        <ol>
          <li><b>01</b><strong>Duyệt</strong></li>
          <li><b>02</b><strong>Soạn &amp; giữ hàng</strong></li>
          <li><b>03</b><strong>QC độc lập</strong></li>
          <li><b>04</b><strong>Xác nhận xuất</strong></li>
        </ol>
      </section>
      <section aria-label="Tình trạng phiếu xuất ngoài" className="external-dispatch-summary-strip">
        <div className="external-dispatch-summary-heading">
          <span aria-hidden="true">EX</span>
          <div>
            <small>TÌNH TRẠNG PHIẾU</small>
            <strong>Số liệu từ danh sách API hiện tại</strong>
          </div>
        </div>
        <div className="external-dispatch-summary-metrics">
          <div data-tone="blue">
            <strong>{listQuery.loading ? '…' : listQuery.error ? '—' : rows.length}</strong>
            <span>Tổng phiếu</span>
          </div>
          <div data-tone="amber">
            <strong>{listQuery.loading ? '…' : listQuery.error ? '—' : dispatchesByStatus(['Picking'])}</strong>
            <span>Đang soạn</span>
          </div>
          <div data-tone="green">
            <strong>{listQuery.loading ? '…' : listQuery.error ? '—' : dispatchesByStatus(['Shipped', 'Delivered'])}</strong>
            <span>Đã xuất / giao</span>
          </div>
        </div>
      </section>
      {notice ? <NoticeBanner message={notice} onDismiss={() => setNotice(null)} /> : null}
      {optionsQuery.error ? <ErrorBanner message={optionsQuery.error} onRetry={optionsQuery.reload} /> : null}
      {listQuery.error ? <ErrorBanner message={listQuery.error} onRetry={listQuery.reload} /> : null}
      <section className="panel external-dispatch-registry">
        <div className="external-dispatch-registry-heading">
          <div>
            <span>DANH SÁCH NGHIỆP VỤ</span>
            <h2>Phiếu xuất ngoài</h2>
          </div>
          <strong>{listQuery.loading ? 'Đang tải' : `${filteredRows.length} phiếu`}</strong>
        </div>
        <div className="external-dispatch-registry-toolbar">
          <label className="search-box">
            <span aria-hidden="true">⌕</span>
            <input
              aria-label="Tìm phiếu xuất ngoài"
              onChange={event => setSearch(event.target.value)}
              placeholder="Tìm số phiếu, kho, người nhận..."
              value={search}
            />
          </label>
          <label className="external-dispatch-status-filter">
            <span>Trạng thái</span>
            <select aria-label="Lọc trạng thái phiếu xuất ngoài" onChange={event => setStatus(event.target.value)} value={status}>
              <option value="">Tất cả trạng thái</option>
              {[
                ['Draft', 'Nháp'],
                ['Approved', 'Đã duyệt'],
                ['Picking', 'Đang soạn hàng'],
                ['Shipped', 'Đã xuất kho'],
                ['Delivered', 'Đã giao'],
                ['Cancelled', 'Đã hủy'],
              ].map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
          </label>
        </div>
        <div className="external-dispatch-table-frame">
          <DataTable
            columns={columns}
            emptyMessage={search || status ? 'Không tìm thấy phiếu xuất ngoài phù hợp.' : 'Chưa có phiếu xuất ngoài phù hợp.'}
            getKey={row => row.externalDispatchId}
            loading={listQuery.loading}
            rows={filteredRows}
          />
        </div>
      </section>
      {createOpen ? (
        <CreateExternalDispatchDialog
          onClose={() => setCreateOpen(false)}
          onSaved={dispatch => {
            setCreateOpen(false)
            setSelectedId(dispatch.externalDispatchId)
            setNotice(`Đã tạo phiếu nháp ${dispatch.dispatchNumber}.`)
            listQuery.reload()
          }}
          options={options}
        />
      ) : null}
      {selectedId !== null ? (
        <ExternalDispatchDetailDialog
          canInspect={canInspect}
          id={selectedId}
          isAdmin={isAdmin}
          onChanged={listQuery.reload}
          onClose={() => setSelectedId(null)}
        />
      ) : null}
    </div>
  )
}

export default ExternalDispatchPage
