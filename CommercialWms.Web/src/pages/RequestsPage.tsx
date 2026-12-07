import { useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import { useParams } from 'react-router-dom'
import { ErrorBanner, PageHeading } from '../components/Ui'
import { useApiQuery } from '../hooks/useApiQuery'
import { getErrorMessage } from '../services/apiClient'
import { requestApi } from '../services/requestApi'
import type { AuthenticatedUserResponse } from './LoginPage'
import type { ProductResponse, UnitResponse, WarehouseResponse } from '../types/contracts'
import type { RequestDetail, RequestListItem, WmsRequestType } from '../types/requests'

interface RequestsPageProps {
  user: AuthenticatedUserResponse
}

interface DraftLine {
  key: number
  productId: string
  unitId: string
  quantity: string
  notes: string
}

const requestTypeLabels: Record<WmsRequestType, string> = {
  Inbound: 'Yêu cầu nhập hàng',
  Outbound: 'Yêu cầu xuất hàng',
  Transfer: 'Điều chuyển kho',
  StockCount: 'Kiểm kê',
  Disposal: 'Hủy hàng',
  Discrepancy: 'Xử lý sai lệch',
}

function RequestsPage({ user }: RequestsPageProps) {
  const { id: routeId } = useParams()
  const [statusFilter, setStatusFilter] = useState('')
  const [selectedId, setSelectedId] = useState<number | null>(null)
  const [requestType, setRequestType] = useState<WmsRequestType>('Inbound')
  const [warehouseId, setWarehouseId] = useState('')
  const [destinationWarehouseId, setDestinationWarehouseId] = useState('')
  const [reason, setReason] = useState('')
  const [lines, setLines] = useState<DraftLine[]>([
    { key: 1, productId: '', unitId: '', quantity: '', notes: '' },
  ])
  const [comment, setComment] = useState('')
  const [rejectionReason, setRejectionReason] = useState('')
  const [approvalSourceId, setApprovalSourceId] = useState('')
  const [busy, setBusy] = useState(false)
  const [actionError, setActionError] = useState<string | null>(null)

  const requestsQuery = useApiQuery<RequestListItem[]>(
    statusFilter ? `/api/requests?status=${encodeURIComponent(statusFilter)}` : '/api/requests',
  )
  const productsQuery = useApiQuery<ProductResponse[]>('/api/products')
  const unitsQuery = useApiQuery<UnitResponse[]>('/api/units')
  const warehousesQuery = useApiQuery<WarehouseResponse[]>('/api/Warehouses')
  const warehouses = warehousesQuery.data ?? []
  const products = (productsQuery.data ?? []).filter((item) => item.isActive)
  const units = (unitsQuery.data ?? []).filter((item) => item.isActive)
  const branchWarehouseIds = useMemo(
    () => new Set(user.warehouseScopes.map((scope) => scope.warehouseId)),
    [user.warehouseScopes],
  )
  const allowedWarehouses = user.roles.includes('Admin')
    ? warehouses.filter((item) => item.isActive)
    : warehouses.filter((item) =>
        item.isActive && item.warehouseType === 'Branch' && branchWarehouseIds.has(item.warehouseId),
      )
  const routedRequestId = routeId && /^\d+$/.test(routeId) ? Number(routeId) : null
  const currentRequestId = routedRequestId ?? selectedId
  const detailQuery = useApiQuery<RequestDetail>(
    currentRequestId === null ? null : `/api/requests/${currentRequestId}`,
  )
  const detail = detailQuery.data
  const selectedRequest = detail?.request
  const isAdmin = user.roles.includes('Admin')
  const isTransferSourceManager = selectedRequest?.sourceWarehouseId !== null
    && selectedRequest?.sourceWarehouseId !== undefined
    && user.warehouseScopes.some(
      (scope) => scope.warehouseId === selectedRequest.sourceWarehouseId
        && scope.assignmentRole === 'Manager',
    )
  const isOwner = selectedRequest?.requesterUserName === user.userName
  const pageError = actionError
    ?? requestsQuery.error
    ?? productsQuery.error
    ?? unitsQuery.error
    ?? warehousesQuery.error
    ?? detailQuery.error

  const requestTypes: WmsRequestType[] = isAdmin
    ? ['Inbound', 'Outbound', 'Transfer', 'StockCount', 'Disposal', 'Discrepancy']
    : ['Inbound', 'Outbound']
  const stockWarehouseOptions = allowedWarehouses

  async function createRequest(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true)
    setActionError(null)
    try {
      const requestWarehouseId = Number(warehouseId)
      const sourceWarehouseId = requestType === 'Outbound'
        ? requestWarehouseId
        : requestType === 'Transfer'
          ? requestWarehouseId
          : requestType === 'StockCount' || requestType === 'Disposal' || requestType === 'Discrepancy'
            ? requestWarehouseId
            : null
      const destinationId = requestType === 'Inbound'
        ? requestWarehouseId
        : requestType === 'Transfer'
          ? Number(destinationWarehouseId)
          : null
      const created = await requestApi.create({
        requestType,
        requesterWarehouseId: isAdmin ? null : requestWarehouseId,
        sourceWarehouseId,
        destinationWarehouseId: destinationId,
        originalRequestId: null,
        reason: reason.trim(),
        lines: lines.map((line) => ({
          productId: Number(line.productId),
          unitId: Number(line.unitId),
          quantity: Number(line.quantity),
          notes: line.notes.trim() || null,
        })),
      })
      setSelectedId(created.request.requestId)
      setReason('')
      setLines([{ key: Date.now(), productId: '', unitId: '', quantity: '', notes: '' }])
      requestsQuery.reload()
    } catch (error) {
      setActionError(getErrorMessage(error))
    } finally {
      setBusy(false)
    }
  }

  async function runAction(action: () => Promise<RequestDetail>) {
    setBusy(true)
    setActionError(null)
    try {
      const result = await action()
      setSelectedId(result.request.requestId)
      requestsQuery.reload()
      detailQuery.reload()
      window.dispatchEvent(new Event('notifications:reload'))
    } catch (error) {
      setActionError(getErrorMessage(error))
    } finally {
      setBusy(false)
    }
  }

  function addLine() {
    setLines((current) => [...current, {
      key: Date.now() + current.length,
      productId: '',
      unitId: '',
      quantity: '',
      notes: '',
    }])
  }

  function updateLine(key: number, patch: Partial<DraftLine>) {
    setLines((current) => current.map((line) => line.key === key ? { ...line, ...patch } : line))
  }

  return (
    <>
      <PageHeading
        description="Tạo yêu cầu kho, theo dõi phê duyệt và lịch sử xử lý. Duyệt yêu cầu không tự cập nhật tồn kho."
        eyebrow="Workflow kho"
        title="Yêu cầu nhập – xuất"
      />
      {pageError ? <ErrorBanner message={pageError} onRetry={() => {
        setActionError(null)
        requestsQuery.reload()
        detailQuery.reload()
      }} /> : null}
      <section className="panel request-create-panel">
        <h2>Tạo yêu cầu</h2>
        <form className="form-stack" onSubmit={(event) => void createRequest(event)}>
          <div className="request-form-grid">
            <label className="form-field"><span>Loại yêu cầu</span>
              <select onChange={(event) => {
                setRequestType(event.target.value as WmsRequestType)
                setWarehouseId('')
                setDestinationWarehouseId('')
              }} value={requestType}>
                {requestTypes.map((type) => <option key={type} value={type}>{requestTypeLabels[type]}</option>)}
              </select>
            </label>
            <label className="form-field"><span>{requestType === 'Inbound' ? 'Kho nhận' : 'Kho nguồn'}</span>
              <select onChange={(event) => setWarehouseId(event.target.value)} required value={warehouseId}>
                <option value="">Chọn kho</option>
                {stockWarehouseOptions.map((warehouse) => <option key={warehouse.warehouseId} value={warehouse.warehouseId}>{warehouse.warehouseCode} — {warehouse.warehouseName}</option>)}
              </select>
            </label>
            {requestType === 'Transfer' ? (
              <label className="form-field"><span>Kho đích</span>
                <select onChange={(event) => setDestinationWarehouseId(event.target.value)} required value={destinationWarehouseId}>
                  <option value="">Chọn kho đích</option>
                  {stockWarehouseOptions.filter((item) => String(item.warehouseId) !== warehouseId).map((warehouse) => <option key={warehouse.warehouseId} value={warehouse.warehouseId}>{warehouse.warehouseCode} — {warehouse.warehouseName}</option>)}
                </select>
              </label>
            ) : null}
          </div>
          <label className="form-field"><span>Lý do</span><textarea maxLength={500} onChange={(event) => setReason(event.target.value)} required value={reason} /></label>
          <div className="request-lines">
            <strong>Sản phẩm và số lượng</strong>
            {lines.map((line, index) => (
              <div className="request-line-row" key={line.key}>
                <label className="form-field"><span>Sản phẩm {index + 1}</span>
                  <select onChange={(event) => updateLine(line.key, { productId: event.target.value })} required value={line.productId}>
                    <option value="">Chọn sản phẩm</option>
                    {products.map((product) => <option key={product.productId} value={product.productId}>{product.sku} — {product.productName}</option>)}
                  </select>
                </label>
                <label className="form-field"><span>Đơn vị</span>
                  <select onChange={(event) => updateLine(line.key, { unitId: event.target.value })} required value={line.unitId}>
                    <option value="">Chọn đơn vị</option>
                    {units.map((unit) => <option key={unit.unitId} value={unit.unitId}>{unit.unitCode} — {unit.unitName}</option>)}
                  </select>
                </label>
                <label className="form-field"><span>Số lượng</span><input min="0.001" onChange={(event) => updateLine(line.key, { quantity: event.target.value })} required step="0.001" type="number" value={line.quantity} /></label>
                <label className="form-field"><span>Ghi chú</span><input maxLength={250} onChange={(event) => updateLine(line.key, { notes: event.target.value })} value={line.notes} /></label>
                {lines.length > 1 ? <button onClick={() => setLines((current) => current.filter((entry) => entry.key !== line.key))} type="button">Bỏ dòng</button> : null}
              </div>
            ))}
            <button onClick={addLine} type="button">Thêm dòng sản phẩm</button>
          </div>
          <button disabled={busy || products.length === 0 || units.length === 0 || allowedWarehouses.length === 0} type="submit">
            {busy ? 'Đang lưu...' : 'Tạo bản nháp'}
          </button>
        </form>
      </section>

      <div className="request-workspace">
        <section className="panel request-list-panel">
          <div className="request-list-heading">
            <h2>Danh sách yêu cầu</h2>
            <select aria-label="Lọc trạng thái" onChange={(event) => setStatusFilter(event.target.value)} value={statusFilter}>
              <option value="">Tất cả trạng thái</option>
              {['Draft', 'Pending', 'Approved', 'Rejected', 'InProgress', 'Completed', 'Cancelled'].map((status) => <option key={status} value={status}>{status}</option>)}
            </select>
          </div>
          {requestsQuery.loading ? <p>Đang tải yêu cầu...</p> : null}
          <div className="request-list">
            {(requestsQuery.data ?? []).map((request) => (
              <button
                className={`request-list-item${currentRequestId === request.requestId ? ' is-selected' : ''}`}
                key={request.requestId}
                onClick={() => setSelectedId(request.requestId)}
                type="button"
              >
                <span><strong>{request.requestNumber}</strong><small>{requestTypeLabels[request.requestType]} · {request.requesterWarehouseCode ?? '—'}</small></span>
                <span className="request-status">{request.status}</span>
              </button>
            ))}
            {!requestsQuery.loading && requestsQuery.data?.length === 0 ? <p>Chưa có yêu cầu phù hợp.</p> : null}
          </div>
        </section>

        <section className="panel request-detail-panel">
          {!detail && selectedId !== null && detailQuery.loading ? <p>Đang tải chi tiết...</p> : null}
          {!selectedRequest ? <p>Chọn yêu cầu để xem chi tiết và thao tác.</p> : (
            <>
              <div className="request-detail-heading">
                <div><h2>{selectedRequest.requestNumber}</h2><p>{requestTypeLabels[selectedRequest.requestType]} · {selectedRequest.status}</p></div>
                <span>{selectedRequest.lineCount} dòng</span>
              </div>
              <p>{selectedRequest.reason}</p>
              <p className="request-warehouse-route">
                {selectedRequest.sourceWarehouseCode ?? 'Nguồn chưa chọn'}
                {' → '}
                {selectedRequest.destinationWarehouseCode ?? 'Đích chưa chọn'}
              </p>
              <div className="table-scroll">
                <table className="data-table">
                  <thead><tr><th>Sản phẩm</th><th>Đơn vị</th><th className="align-right">Số lượng</th></tr></thead>
                  <tbody>{detail?.lines.map((line) => (
                    <tr key={line.requestLineId}><td>{line.sku} — {line.productName}</td><td>{line.unitCode}</td><td className="align-right">{line.quantity}</td></tr>
                  ))}</tbody>
                </table>
              </div>
              <RequestActions
                approvalSourceId={approvalSourceId}
                busy={busy}
                comment={comment}
                detail={detail}
                isAdmin={isAdmin}
                isOwner={isOwner}
                isTransferSourceManager={isTransferSourceManager}
                onAction={runAction}
                onApprovalSourceChange={setApprovalSourceId}
                onCommentChange={setComment}
                onRejectionReasonChange={setRejectionReason}
                rejectionReason={rejectionReason}
                warehouses={allowedWarehouses}
              />
              <div className="request-history">
                <h3>Nhật ký thao tác</h3>
                {detail?.history.map((entry) => (
                  <div className="request-history-row" key={entry.requestHistoryId}>
                    <strong>{entry.actionName}</strong><span>{entry.userName ?? '—'} · {new Date(entry.createdAt).toLocaleString()}</span>
                    {entry.comment ? <p>{entry.comment}</p> : null}
                  </div>
                ))}
              </div>
            </>
          )}
        </section>
      </div>
    </>
  )
}

interface RequestActionsProps {
  detail: RequestDetail | undefined
  isAdmin: boolean
  isOwner: boolean
  isTransferSourceManager: boolean
  warehouses: WarehouseResponse[]
  comment: string
  rejectionReason: string
  approvalSourceId: string
  busy: boolean
  onCommentChange: (value: string) => void
  onRejectionReasonChange: (value: string) => void
  onApprovalSourceChange: (value: string) => void
  onAction: (action: () => Promise<RequestDetail>) => Promise<void>
}

function RequestActions(props: RequestActionsProps) {
  const request = props.detail?.request
  if (!request) return null
  const isPending = request.status === 'Pending'
  const isDraft = request.status === 'Draft'
  const isApproved = request.status === 'Approved'
  const isTransfer = request.requestType === 'Transfer'

  return (
    <div className="request-actions">
      <label className="form-field"><span>Ghi chú thao tác</span><input maxLength={500} onChange={(event) => props.onCommentChange(event.target.value)} value={props.comment} /></label>
      {isDraft && (props.isAdmin || props.isOwner) ? (
        <button disabled={props.busy} onClick={() => void props.onAction(() => requestApi.submit(request.requestId, props.comment))} type="button">Gửi duyệt</button>
      ) : null}
      {isPending && props.isAdmin && !isTransfer ? (
        <>
          {request.requestType === 'Inbound' ? (
            <label className="form-field"><span>Kho nguồn được duyệt</span>
              <select onChange={(event) => props.onApprovalSourceChange(event.target.value)} required value={props.approvalSourceId}>
                <option value="">Chọn kho nguồn</option>
                {props.warehouses.filter((warehouse) => warehouse.warehouseId !== request.destinationWarehouseId).map((warehouse) => <option key={warehouse.warehouseId} value={warehouse.warehouseId}>{warehouse.warehouseCode} — {warehouse.warehouseName}</option>)}
              </select>
            </label>
          ) : null}
          <button disabled={props.busy || (request.requestType === 'Inbound' && !props.approvalSourceId)} onClick={() => void props.onAction(() => requestApi.approve(request.requestId, props.approvalSourceId ? Number(props.approvalSourceId) : null, props.comment))} type="button">Duyệt</button>
          <label className="form-field"><span>Lý do từ chối</span><input maxLength={500} onChange={(event) => props.onRejectionReasonChange(event.target.value)} value={props.rejectionReason} /></label>
          <button disabled={props.busy || !props.rejectionReason.trim()} onClick={() => void props.onAction(() => requestApi.reject(request.requestId, props.rejectionReason))} type="button">Từ chối</button>
        </>
      ) : null}
      {isPending && isTransfer && props.isTransferSourceManager ? (
        <>
          <label className="form-field"><span>Lý do từ chối điều chuyển</span><input maxLength={500} onChange={(event) => props.onRejectionReasonChange(event.target.value)} value={props.rejectionReason} /></label>
          <button disabled={props.busy} onClick={() => void props.onAction(() => requestApi.transferResponse(request.requestId, true, props.comment))} type="button">Chấp nhận điều chuyển</button>
          <button disabled={props.busy || !props.rejectionReason.trim()} onClick={() => void props.onAction(() => requestApi.transferResponse(request.requestId, false, props.rejectionReason))} type="button">Từ chối điều chuyển</button>
        </>
      ) : null}
      {request.status === 'Rejected' && isTransfer && props.isAdmin ? (
        <>
          <label className="form-field"><span>Kho nguồn thay thế</span>
            <select onChange={(event) => props.onApprovalSourceChange(event.target.value)} value={props.approvalSourceId}>
              <option value="">Chọn kho nguồn mới</option>
              {props.warehouses.filter((warehouse) => warehouse.warehouseId !== request.destinationWarehouseId).map((warehouse) => <option key={warehouse.warehouseId} value={warehouse.warehouseId}>{warehouse.warehouseCode} — {warehouse.warehouseName}</option>)}
            </select>
          </label>
          <button disabled={props.busy || !props.approvalSourceId || !props.comment.trim()} onClick={() => void props.onAction(() => requestApi.changeSource(request.requestId, Number(props.approvalSourceId), props.comment))} type="button">Chọn kho khác và gửi lại</button>
        </>
      ) : null}
      {isApproved && props.isAdmin ? (
        <button disabled={props.busy} onClick={() => void props.onAction(() => requestApi.start(request.requestId, props.comment))} type="button">Bắt đầu xử lý</button>
      ) : null}
      {(isDraft || isPending || isApproved) && (props.isOwner || props.isAdmin) ? (
        <button disabled={props.busy} onClick={() => void props.onAction(() => requestApi.cancel(request.requestId, props.comment))} type="button">Hủy yêu cầu</button>
      ) : null}
      {isApproved || request.status === 'InProgress' ? (
        <p className="request-stock-note">Phê duyệt/bắt đầu không thay đổi tồn kho. Xác nhận xuất/nhận thực tế chưa được nối trong giai đoạn này.</p>
      ) : null}
    </div>
  )
}

export default RequestsPage
