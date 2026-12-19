import { useMemo, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { ErrorBanner, Icon, Modal, PageHeading } from '../components/Ui'
import { PermissionButton } from '../components/PermissionButton'
import { useApiQuery } from '../hooks/useApiQuery'
import { getErrorMessage } from '../services/apiClient'
import { requestApi } from '../services/requestApi'
import type { AuthenticatedUserResponse } from './LoginPage'
import type {
  InventoryStockPageResponse,
  ProductResponse,
  UnitResponse,
  WarehouseResponse,
} from '../types/contracts'
import type {
  RequestDetail,
  RequestListItem,
  RequestStockTransferAllocationOptions,
  StockTransferCreateRequest,
  WmsRequestType,
} from '../types/requests'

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

interface TransferAllocationDraft {
  key: number
  requestLineId: string
  stockKey: string
  destinationBinId: string
  quantity: string
}

interface TransferQuantityDraft {
  [transferDetailId: number]: string
}

interface TransferQualityDraft {
  [transferDetailId: number]: {
    accepted: string
    rejected: string
  }
}

type RequestStateUpdate<T> = T | ((current: T) => T)

function useRequestScopedState<T>(
  requestId: number | null,
  initialValue: T,
): [T, (update: RequestStateUpdate<T>) => void] {
  const [state, setState] = useState({ requestId, value: initialValue })
  const value = state.requestId === requestId ? state.value : initialValue
  const setValue = (update: RequestStateUpdate<T>) => {
    setState((current) => {
      const currentValue = current.requestId === requestId ? current.value : initialValue
      return {
        requestId,
        value: typeof update === 'function'
          ? (update as (previous: T) => T)(currentValue)
          : update,
      }
    })
  }
  return [value, setValue]
}

const emptyAllocations: TransferAllocationDraft[] = []
const emptyQuantities: TransferQuantityDraft = {}
const emptyQualityQuantities: TransferQualityDraft = {}
const emptyApprovedQuantities: Record<number, string> = {}

const requestTypeLabels: Record<WmsRequestType, string> = {
  Inbound: 'Yêu cầu nhập hàng',
  Outbound: 'Yêu cầu xuất hàng',
  Transfer: 'Yêu cầu cấp hàng / điều chuyển',
  StockCount: 'Kiểm kê',
  Disposal: 'Hủy hàng',
  Discrepancy: 'Xử lý sai lệch',
}

const requestStatuses = [
  'Draft',
  'Pending',
  'Approved',
  'Rejected',
  'InProgress',
  'PartiallyFulfilled',
  'Shipped',
  'PartiallyReceived',
  'Completed',
  'Cancelled',
] as const

const requestStatusLabels: Record<(typeof requestStatuses)[number], string> = {
  Draft: 'Bản nháp',
  Pending: 'Chờ duyệt',
  Approved: 'Đã duyệt',
  Rejected: 'Từ chối',
  InProgress: 'Đang xử lý',
  PartiallyFulfilled: 'Xuất một phần',
  Shipped: 'Đang giao',
  PartiallyReceived: 'Nhận một phần',
  Completed: 'Hoàn tất',
  Cancelled: 'Đã hủy',
}

const requestStatusDescriptions: Record<(typeof requestStatuses)[number], string> = {
  Draft: 'Bản nháp · chưa gửi duyệt',
  Pending: 'Đang chờ người có thẩm quyền duyệt',
  Approved: 'Đã duyệt · chờ kho nguồn tiếp nhận và điều phối',
  Rejected: 'Yêu cầu đã bị từ chối',
  InProgress: 'Đang xử lý phiếu điều chuyển',
  PartiallyFulfilled: 'Kho nguồn đã xuất một phần',
  Shipped: 'Hàng đã xuất · đang trong quá trình giao',
  PartiallyReceived: 'Đã nhận một phần · tiếp tục nhận và kiểm tra chất lượng',
  Completed: 'Đã hoàn tất nhận hàng và phân loại QC',
  Cancelled: 'Yêu cầu đã bị hủy',
}

function requestStatusLabel(status: string) {
  return status in requestStatusLabels
    ? requestStatusLabels[status as keyof typeof requestStatusLabels]
    : status
}

function formatRequestDate(value: string) {
  return new Date(value).toLocaleString('vi-VN', {
    dateStyle: 'medium',
    timeStyle: 'short',
  })
}

function formatRequestDateKey(value: string) {
  const date = new Date(value)
  return [
    date.getFullYear(),
    String(date.getMonth() + 1).padStart(2, '0'),
    String(date.getDate()).padStart(2, '0'),
  ].join('-')
}

function RequestsPage({ user }: RequestsPageProps) {
  const { id: routeId } = useParams()
  const navigate = useNavigate()
  const [searchText, setSearchText] = useState('')
  const [statusFilter, setStatusFilter] = useState('')
  const [warehouseFilter, setWarehouseFilter] = useState('')
  const [sourceFilter, setSourceFilter] = useState('')
  const [destinationFilter, setDestinationFilter] = useState('')
  const [dateFromFilter, setDateFromFilter] = useState('')
  const [dateToFilter, setDateToFilter] = useState('')
  const [sortOrder, setSortOrder] = useState('newest')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)
  const [selectedId, setSelectedId] = useState<number | null>(null)
  const [editingDraftId, setEditingDraftId] = useState<number | null>(null)
  const createPanelRef = useRef<HTMLDetailsElement>(null)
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

  const requestsQuery = useApiQuery<RequestListItem[]>('/api/requests')
  const productsQuery = useApiQuery<ProductResponse[]>('/api/products')
  const unitsQuery = useApiQuery<UnitResponse[]>('/api/units')
  const warehousesQuery = useApiQuery<WarehouseResponse[]>('/api/Warehouses')
  const warehouses = warehousesQuery.data ?? []
  const products = (productsQuery.data ?? []).filter((item) => item.isActive)
  const units = (unitsQuery.data ?? []).filter((item) => item.isActive)
  const isAdmin = user.roles.includes('Admin')
  const branchWarehouseIds = useMemo(
    () => new Set(user.warehouseScopes.map((scope) => scope.warehouseId)),
    [user.warehouseScopes],
  )
  const allowedWarehouses = isAdmin
    ? warehouses.filter((item) => item.isActive)
    : warehouses.filter((item) =>
        item.isActive && branchWarehouseIds.has(item.warehouseId),
      )
  const branchWarehouses = allowedWarehouses.filter((item) => item.warehouseType === 'Branch')
  const routedRequestId = routeId && /^\d+$/.test(routeId) ? Number(routeId) : null
  const currentRequestId = routedRequestId ?? selectedId
  const [allocations, setAllocations] = useRequestScopedState(currentRequestId, emptyAllocations)
  const [shipmentQuantities, setShipmentQuantities] = useRequestScopedState(currentRequestId, emptyQuantities)
  const [receiptQuantities, setReceiptQuantities] = useRequestScopedState(currentRequestId, emptyQuantities)
  const [qualityQuantities, setQualityQuantities] = useRequestScopedState(currentRequestId, emptyQualityQuantities)
  const [approvedQuantityOverrides, setApprovedQuantityOverrides] = useRequestScopedState(
    currentRequestId,
    emptyApprovedQuantities,
  )
  const detailQuery = useApiQuery<RequestDetail>(
    currentRequestId === null ? null : `/api/requests/${currentRequestId}`,
  )
  const detail = detailQuery.data
  const approvedQuantities = useMemo(() => Object.fromEntries(
    (detail?.lines ?? []).map((line) => [
      line.requestLineId,
      approvedQuantityOverrides[line.requestLineId] ?? String(line.approvedQuantity ?? line.quantity),
    ]),
  ), [detail?.lines, approvedQuantityOverrides])
  const selectedRequest = detail?.request
  const isTransferSourceManager = selectedRequest?.sourceWarehouseId !== null
    && selectedRequest?.sourceWarehouseId !== undefined
    && user.warehouseScopes.some(
      (scope) => scope.warehouseId === selectedRequest.sourceWarehouseId
        && scope.assignmentRole === 'Manager',
    )
  const sourceResponse = [...(detail?.history ?? [])].reverse().find((entry) =>
    entry.sourceAssignmentVersion === selectedRequest?.sourceAssignmentVersion
      && (entry.actionName === 'SourceAccepted' || entry.actionName === 'SourceRejected'),
  )
  const sourceAccepted = sourceResponse?.actionName === 'SourceAccepted'
  const isTransportRequest = selectedRequest?.requestType === 'Transfer'
    || selectedRequest?.requestType === 'Inbound'
  const canAllocateStockTransfer = selectedRequest?.status === 'Approved'
    && isTransportRequest
    && sourceAccepted
    && !detail?.stockTransfer
    && (isAdmin || isTransferSourceManager)
  const transferStockQuery = useApiQuery<InventoryStockPageResponse>(
    canAllocateStockTransfer && selectedRequest?.sourceWarehouseId
      ? `/api/inventory?warehouseId=${selectedRequest.sourceWarehouseId}&availableOnly=true&pageSize=100`
      : null,
  )
  const allocationOptionsQuery = useApiQuery<RequestStockTransferAllocationOptions>(
    canAllocateStockTransfer && selectedRequest
      ? `/api/requests/${selectedRequest.requestId}/stock-transfer-allocation-options`
      : null,
  )
  const destinationBins = allocationOptionsQuery.data?.destinationBins ?? []
  const isOwner = selectedRequest?.requesterUserName === user.userName
  const sourceRejected = sourceResponse?.actionName === 'SourceRejected'
  const isSelectedSourceManager = approvalSourceId
    ? user.warehouseScopes.some((scope) =>
        scope.warehouseId === Number(approvalSourceId) && scope.assignmentRole === 'Manager',
      )
    : false
  const pageError = actionError
    ?? requestsQuery.error
    ?? productsQuery.error
    ?? unitsQuery.error
    ?? warehousesQuery.error
    ?? transferStockQuery.error
    ?? allocationOptionsQuery.error

  const requestTypes: WmsRequestType[] = isAdmin
    ? ['Inbound', 'Outbound', 'Transfer', 'StockCount', 'Disposal', 'Discrepancy']
    : editingDraftId !== null ? [requestType] : ['Transfer']
  const stockWarehouseOptions = isAdmin ? allowedWarehouses : branchWarehouses
  const requesterWarehouseFilters = [...new Map(
    (requestsQuery.data ?? [])
      .filter((request) => request.requesterWarehouseId !== null)
      .map((request) => [
        request.requesterWarehouseId!,
        request.requesterWarehouseCode ?? `Warehouse ${request.requesterWarehouseId}`,
      ]),
  ).entries()]
  const sourceWarehouseFilters = [...new Map(
    (requestsQuery.data ?? [])
      .filter((request) => request.sourceWarehouseId !== null)
      .map((request) => [
        request.sourceWarehouseId!,
        request.sourceWarehouseCode ?? `Warehouse ${request.sourceWarehouseId}`,
      ]),
  ).entries()]
  const destinationWarehouseFilters = [...new Map(
    (requestsQuery.data ?? [])
      .filter((request) => request.destinationWarehouseId !== null)
      .map((request) => [
        request.destinationWarehouseId!,
        request.destinationWarehouseCode ?? `Warehouse ${request.destinationWarehouseId}`,
      ]),
  ).entries()]
  const filteredRequests = (requestsQuery.data ?? []).filter((request) => {
    const requestDate = formatRequestDateKey(request.createdAt)
    return (!searchText || request.requestNumber.toLocaleLowerCase().includes(searchText.trim().toLocaleLowerCase()))
      && (!statusFilter || request.status === statusFilter)
      && (!warehouseFilter || String(request.requesterWarehouseId) === warehouseFilter)
      && (!sourceFilter || String(request.sourceWarehouseId) === sourceFilter)
      && (!destinationFilter || String(request.destinationWarehouseId) === destinationFilter)
      && (!dateFromFilter || requestDate >= dateFromFilter)
      && (!dateToFilter || requestDate <= dateToFilter)
  }).sort((left, right) => {
    if (sortOrder === 'oldest') return left.createdAt.localeCompare(right.createdAt)
    if (sortOrder === 'number') return left.requestNumber.localeCompare(right.requestNumber, 'vi')
    return right.createdAt.localeCompare(left.createdAt)
  })
  const totalPages = Math.max(1, Math.ceil(filteredRequests.length / pageSize))
  const currentPage = Math.min(page, totalPages)
  const pagedRequests = filteredRequests.slice((currentPage - 1) * pageSize, currentPage * pageSize)
  const requests = requestsQuery.data ?? []
  const statusCounts = requestStatuses.map((status) => ({
    status,
    count: requests.filter((request) => request.status === status).length,
  }))

  async function createRequest(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true)
    setActionError(null)
    try {
      if (editingDraftId !== null) {
        await requestApi.updateDraft(editingDraftId, {
          reason: reason.trim(),
          lines: lines.map((line) => ({
            productId: Number(line.productId),
            unitId: Number(line.unitId),
            quantity: Number(line.quantity),
            notes: line.notes.trim() || null,
          })),
        })
        setEditingDraftId(null)
        setReason('')
        setLines([{ key: Date.now(), productId: '', unitId: '', quantity: '', notes: '' }])
        requestsQuery.reload()
        detailQuery.reload()
        return
      }
      const requestWarehouseId = Number(warehouseId)
      const sourceWarehouseId = requestType === 'Outbound'
        ? requestWarehouseId
        : requestType === 'Transfer' && isAdmin
          ? requestWarehouseId
          : requestType === 'StockCount' || requestType === 'Disposal' || requestType === 'Discrepancy'
            ? requestWarehouseId
            : null
      const destinationId = requestType === 'Inbound'
        ? requestWarehouseId
        : requestType === 'Transfer'
          ? isAdmin ? Number(destinationWarehouseId) : requestWarehouseId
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
      navigate(`/requests/${created.request.requestId}`)
      setReason('')
      setLines([{ key: Date.now(), productId: '', unitId: '', quantity: '', notes: '' }])
      requestsQuery.reload()
    } catch (error) {
      setActionError(getErrorMessage(error))
    } finally {
      setBusy(false)
    }
  }

  async function runAction(action: () => Promise<RequestDetail>): Promise<boolean> {
    setBusy(true)
    setActionError(null)
    try {
      const result = await action()
      setSelectedId(result.request.requestId)
      requestsQuery.reload()
      detailQuery.reload()
      window.dispatchEvent(new Event('notifications:reload'))
      return true
    } catch (error) {
      setActionError(getErrorMessage(error))
      return false
    } finally {
      setBusy(false)
    }
  }

  async function createStockTransfer() {
    if (!selectedRequest) return
    setBusy(true)
    setActionError(null)
    try {
      const request: StockTransferCreateRequest = {
        details: allocations.map((item) => {
          const [lotId, sourceBinId] = item.stockKey.split(':').map(Number)
          return {
            requestLineId: Number(item.requestLineId),
            lotId,
            sourceBinId,
            destinationBinId: Number(item.destinationBinId),
            quantity: Number(item.quantity),
          }
        }),
      }
      await requestApi.createStockTransfer(selectedRequest.requestId, request)
      requestsQuery.reload()
      detailQuery.reload()
      window.dispatchEvent(new Event('notifications:reload'))
    } catch (error) {
      setActionError(getErrorMessage(error))
    } finally {
      setBusy(false)
    }
  }

  function addAllocation(requestLineId: number) {
    setAllocations((current) => [...current, {
      key: Date.now() + current.length,
      requestLineId: String(requestLineId),
      stockKey: '',
      destinationBinId: '',
      quantity: '',
    }])
  }

  function updateAllocation(key: number, patch: Partial<TransferAllocationDraft>) {
    setAllocations((current) => current.map((item) => item.key === key ? { ...item, ...patch } : item))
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

  function startEditingDraft() {
    if (!detail || !selectedRequest) return
    setEditingDraftId(selectedRequest.requestId)
    setRequestType(selectedRequest.requestType)
    setWarehouseId(String(
      selectedRequest.requesterWarehouseId
      ?? selectedRequest.sourceWarehouseId
      ?? selectedRequest.destinationWarehouseId
      ?? '',
    ))
    setDestinationWarehouseId(String(selectedRequest.destinationWarehouseId ?? ''))
    setReason(selectedRequest.reason)
    setLines(detail.lines.map((line) => ({
      key: line.requestLineId,
      productId: String(line.productId),
      unitId: String(line.unitId),
      quantity: String(line.quantity),
      notes: line.notes ?? '',
    })))
  }

  function removeAllocation(key: number) {
    setAllocations((current) => current.filter((item) => item.key !== key))
  }

  return (
    <div className="wms-page requests-page">
      <PageHeading
        description="Tạo yêu cầu cấp hàng, theo dõi duyệt, điều phối, xuất kho, nhận hàng và QC theo chứng từ thực tế."
        eyebrow="Workflow kho"
        title="Yêu cầu nhập – xuất"
        action={editingDraftId === null ? (
          <PermissionButton
            className="btn btn-primary request-create-action"
            onClick={() => {
              if (createPanelRef.current) {
                createPanelRef.current.open = true
                createPanelRef.current.scrollIntoView({ behavior: 'smooth', block: 'start' })
              }
            }}
            permissionCode="requests.create"
            type="button"
          >
            <span aria-hidden="true">+</span> Tạo yêu cầu mới
          </PermissionButton>
        ) : null}
      />
      <section aria-label="Luồng yêu cầu và điều chuyển" className="request-workflow">
        <div className="request-workflow-copy">
          <span className="request-workflow-icon"><Icon name="request" size={20} /></span>
          <span>
            <strong>Điều phối yêu cầu liên kho</strong>
            <small>Yêu cầu chỉ hoàn tất sau khi kho nhận QC đạt và ghi nhận tồn.</small>
          </span>
        </div>
        <ol className="request-workflow-steps">
          <li><span>01</span><strong>Yêu cầu</strong><small>Kho đích khai báo</small></li>
          <li><span>02</span><strong>Duyệt &amp; phân bổ</strong><small>Kiểm tra nguồn hàng</small></li>
          <li><span>03</span><strong>Xuất &amp; nhận</strong><small>Theo dõi lượng thực tế</small></li>
          <li><span>04</span><strong>QC kho đích</strong><small>Chỉ Accepted cộng tồn</small></li>
        </ol>
      </section>
      {pageError ? <ErrorBanner message={pageError} onRetry={() => {
        setActionError(null)
        requestsQuery.reload()
        detailQuery.reload()
      }} /> : null}
      <details
        className="panel request-create-panel"
        open={editingDraftId !== null || undefined}
        ref={createPanelRef}
      >
        <summary>
          <span aria-hidden="true" className="request-create-summary-icon">{editingDraftId === null ? '+' : '✎'}</span>
          <span className="request-create-summary-copy">
            <strong>{editingDraftId === null ? 'Tạo yêu cầu mới' : 'Chỉnh sửa bản nháp'}</strong>
            <small>{editingDraftId === null
              ? 'Khai báo loại yêu cầu, kho xử lý và các dòng sản phẩm.'
              : 'Cập nhật thông tin của yêu cầu đang ở trạng thái bản nháp.'}</small>
          </span>
          <span aria-hidden="true" className="request-create-summary-toggle">⌄</span>
        </summary>
        <form className="form-stack" onSubmit={(event) => void createRequest(event)}>
          <div className="request-form-grid">
            <label className="form-field"><span>Loại yêu cầu</span>
              <select disabled={editingDraftId !== null} onChange={(event) => {
                setRequestType(event.target.value as WmsRequestType)
                setWarehouseId('')
                setDestinationWarehouseId('')
              }} value={requestType}>
                {requestTypes.map((type) => <option key={type} value={type}>{requestTypeLabels[type]}</option>)}
              </select>
            </label>
            <label className="form-field"><span>{!isAdmin ? 'Kho yêu cầu' : requestType === 'Inbound' ? 'Kho nhận' : 'Kho nguồn'}</span>
              <select disabled={editingDraftId !== null} onChange={(event) => setWarehouseId(event.target.value)} required value={warehouseId}>
                <option value="">Chọn kho</option>
                {stockWarehouseOptions.map((warehouse) => <option key={warehouse.warehouseId} value={warehouse.warehouseId}>{warehouse.warehouseCode} — {warehouse.warehouseName}</option>)}
              </select>
            </label>
            {requestType === 'Transfer' && isAdmin ? (
              <label className="form-field"><span>Kho đích</span>
                <select disabled={editingDraftId !== null} onChange={(event) => setDestinationWarehouseId(event.target.value)} required value={destinationWarehouseId}>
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
          <PermissionButton disabled={busy || products.length === 0 || units.length === 0 || allowedWarehouses.length === 0} permissionCode={editingDraftId === null ? 'requests.create' : 'requests.update'} type="submit">
            {busy ? 'Đang lưu...' : editingDraftId === null ? 'Tạo bản nháp' : 'Lưu thay đổi'}
          </PermissionButton>
          {editingDraftId !== null ? (
            <button disabled={busy} onClick={() => {
              setEditingDraftId(null)
              setReason('')
              setLines([{ key: Date.now(), productId: '', unitId: '', quantity: '', notes: '' }])
            }} type="button">Hủy chỉnh sửa</button>
          ) : null}
        </form>
      </details>

      <section className="request-status-overview" aria-label="Tổng quan trạng thái yêu cầu">
        <button
          aria-pressed={!statusFilter}
          className={`request-status-kpi${!statusFilter ? ' is-active' : ''}`}
          data-status="all"
          onClick={() => {
            setStatusFilter('')
            setPage(1)
          }}
          type="button"
        >
          <span>Tất cả</span><strong>{requests.length}</strong>
        </button>
        {statusCounts.map(({ status, count }) => (
          <button
            aria-pressed={statusFilter === status}
            className={`request-status-kpi${statusFilter === status ? ' is-active' : ''}`}
            data-status={status.toLocaleLowerCase()}
            key={status}
            onClick={() => {
              setStatusFilter(statusFilter === status ? '' : status)
              setPage(1)
            }}
            type="button"
          >
            <span>{requestStatusLabel(status)}</span><strong>{count}</strong>
          </button>
        ))}
      </section>

      <section className="panel request-list-panel">
        <div className="request-list-heading">
          <div>
            <h2>Yêu cầu kho</h2>
            <p className="request-list-caption">
              {filteredRequests.length} kết quả
              {statusFilter ? ` · ${requestStatusLabel(statusFilter)}` : ''}
            </p>
          </div>
          <label className="request-search">
            <span className="sr-only">Tìm theo mã phiếu</span>
            <input
              onChange={(event) => {
                setSearchText(event.target.value)
                setPage(1)
              }}
              placeholder="Tìm mã phiếu..."
              type="search"
              value={searchText}
            />
          </label>
        </div>
        <div className="request-list-filters">
          <label className="form-field">
            <span>Trạng thái</span>
            <select onChange={(event) => {
              setStatusFilter(event.target.value)
              setPage(1)
            }} value={statusFilter}>
              <option value="">Tất cả trạng thái</option>
              {requestStatuses.map((status) => <option key={status} value={status}>{requestStatusLabel(status)}</option>)}
            </select>
          </label>
          <label className="form-field">
            <span>Kho yêu cầu</span>
            <select onChange={(event) => {
              setWarehouseFilter(event.target.value)
              setPage(1)
            }} value={warehouseFilter}>
              <option value="">Tất cả kho</option>
              {requesterWarehouseFilters.map(([id, code]) => <option key={id} value={id}>{code}</option>)}
            </select>
          </label>
          <label className="form-field">
            <span>Kho nguồn</span>
            <select onChange={(event) => {
              setSourceFilter(event.target.value)
              setPage(1)
            }} value={sourceFilter}>
              <option value="">Tất cả nguồn</option>
              {sourceWarehouseFilters.map(([id, code]) => <option key={id} value={id}>{code}</option>)}
            </select>
          </label>
          <label className="form-field">
            <span>Kho đích</span>
            <select onChange={(event) => {
              setDestinationFilter(event.target.value)
              setPage(1)
            }} value={destinationFilter}>
              <option value="">Tất cả kho đích</option>
              {destinationWarehouseFilters.map(([id, code]) => <option key={id} value={id}>{code}</option>)}
            </select>
          </label>
          <label className="form-field">
            <span>Từ ngày</span>
            <input onChange={(event) => {
              setDateFromFilter(event.target.value)
              setPage(1)
            }} type="date" value={dateFromFilter} />
          </label>
          <label className="form-field">
            <span>Đến ngày</span>
            <input onChange={(event) => {
              setDateToFilter(event.target.value)
              setPage(1)
            }} type="date" value={dateToFilter} />
          </label>
          <label className="form-field">
            <span>Sắp xếp</span>
            <select onChange={(event) => setSortOrder(event.target.value)} value={sortOrder}>
              <option value="newest">Mới nhất</option>
              <option value="oldest">Cũ nhất</option>
              <option value="number">Mã phiếu</option>
            </select>
          </label>
        </div>
        <div className="table-scroll request-table-scroll">
          <table className="data-table request-table">
            <thead>
              <tr>
                <th scope="col">Mã phiếu</th>
                <th scope="col">Loại yêu cầu</th>
                <th scope="col">Kho yêu cầu</th>
                <th scope="col">Kho xử lý</th>
                <th className="align-right" scope="col">Dòng hàng</th>
                <th scope="col">Ngày tạo</th>
                <th scope="col">Trạng thái</th>
                <th className="align-right" scope="col"><span className="sr-only">Thao tác</span></th>
              </tr>
            </thead>
            <tbody>
              {requestsQuery.loading ? (
                <tr><td className="table-message" colSpan={8}>Đang tải yêu cầu...</td></tr>
              ) : pagedRequests.length === 0 ? (
                <tr><td className="table-message" colSpan={8}>Chưa có yêu cầu phù hợp.</td></tr>
              ) : pagedRequests.map((request) => (
                <tr key={request.requestId}>
                  <td>
                    <button
                      className="request-number-link"
                      onClick={() => {
                        setSelectedId(request.requestId)
                        setEditingDraftId(null)
                        setApprovalSourceId('')
                        setRejectionReason('')
                        setComment('')
                        navigate(`/requests/${request.requestId}`)
                      }}
                      type="button"
                    >{request.requestNumber}</button>
                  </td>
                  <td>{requestTypeLabels[request.requestType]}</td>
                  <td>{request.requesterWarehouseCode ?? '—'}</td>
                  <td>{request.sourceWarehouseCode ?? '—'} <span className="request-route-arrow">→</span> {request.destinationWarehouseCode ?? '—'}</td>
                  <td className="align-right request-quantity">{request.lineCount}</td>
                  <td className="request-date">{formatRequestDate(request.createdAt)}</td>
                  <td><span className={`request-status-badge status-${request.status.toLocaleLowerCase()}`}>{requestStatusLabel(request.status)}</span></td>
                  <td className="align-right">
                    <button
                      aria-label={`Xem chi tiết ${request.requestNumber}`}
                      className="request-open-button"
                      onClick={() => {
                        setSelectedId(request.requestId)
                        setEditingDraftId(null)
                        setApprovalSourceId('')
                        setRejectionReason('')
                        setComment('')
                        navigate(`/requests/${request.requestId}`)
                      }}
                      type="button"
                    >Chi tiết</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <div className="request-pagination">
          <span>
            {filteredRequests.length === 0
              ? '0 kết quả'
              : `${(currentPage - 1) * pageSize + 1}–${Math.min(currentPage * pageSize, filteredRequests.length)} / ${filteredRequests.length}`}
          </span>
          <div>
            <label>
              <span className="sr-only">Số dòng mỗi trang</span>
              <select onChange={(event) => {
                setPageSize(Number(event.target.value))
                setPage(1)
              }} value={pageSize}>
                <option value={10}>10 / trang</option>
                <option value={20}>20 / trang</option>
                <option value={50}>50 / trang</option>
              </select>
            </label>
            <button disabled={currentPage <= 1} onClick={() => setPage(currentPage - 1)} type="button">Trước</button>
            <span>Trang {currentPage} / {totalPages}</span>
            <button disabled={currentPage >= totalPages} onClick={() => setPage(currentPage + 1)} type="button">Sau</button>
          </div>
        </div>
      </section>

      {currentRequestId !== null ? (
        <Modal
          className="request-detail-modal"
          description={selectedRequest
            ? `${requestStatusLabel(selectedRequest.status)} · ${requestStatusDescriptions[selectedRequest.status as keyof typeof requestStatusDescriptions] ?? ''}`
            : 'Đang tải thông tin yêu cầu'}
          onClose={() => {
            setSelectedId(null)
            setEditingDraftId(null)
            navigate('/requests')
          }}
          title={selectedRequest?.requestNumber ?? 'Chi tiết yêu cầu'}
          wide
        >
          {detailQuery.loading && !selectedRequest ? <p>Đang tải chi tiết yêu cầu...</p> : null}
          {detailQuery.error ? <ErrorBanner message={detailQuery.error} onRetry={detailQuery.reload} /> : null}
          {selectedRequest ? (
            <div className="request-detail-content">
              <section className="request-detail-section">
                <h3>Thông tin phiếu</h3>
                <dl className="request-info-grid">
                  <div><dt>Loại yêu cầu</dt><dd>{requestTypeLabels[selectedRequest.requestType]}</dd></div>
                  <div><dt>Kho yêu cầu</dt><dd>{selectedRequest.requesterWarehouseCode ?? '—'}</dd></div>
                  <div><dt>Kho nguồn</dt><dd>{selectedRequest.sourceWarehouseCode ?? 'Chưa chọn'}</dd></div>
                  <div><dt>Kho đích</dt><dd>{selectedRequest.destinationWarehouseCode ?? 'Chưa chọn'}</dd></div>
                  <div><dt>Người tạo</dt><dd>{selectedRequest.requesterUserName}</dd></div>
                  <div><dt>Ngày tạo</dt><dd>{formatRequestDate(selectedRequest.createdAt)}</dd></div>
                  <div className="request-info-reason"><dt>Lý do</dt><dd>{selectedRequest.reason}</dd></div>
                </dl>
              </section>
              <section className="request-detail-section">
                <h3>Sản phẩm và tiến độ số lượng</h3>
                <div className="table-scroll">
                  <table className="data-table request-detail-table">
                    <thead><tr><th scope="col">Sản phẩm</th><th scope="col">Đơn vị</th><th className="align-right" scope="col">Yêu cầu</th><th className="align-right" scope="col">Duyệt</th><th className="align-right" scope="col">Đã xuất</th><th className="align-right" scope="col">Đã nhận</th><th className="align-right" scope="col">QC đạt / lỗi</th></tr></thead>
                    <tbody>{detail?.lines.map((line) => (
                      <tr key={line.requestLineId}>
                        <td>{line.sku} — {line.productName}</td>
                        <td>{line.unitCode}</td>
                        <td className="align-right">{line.quantity}</td>
                        <td className="align-right">{line.approvedQuantity ?? '—'}</td>
                        <td className="align-right">{line.shippedQuantity ?? 'Chưa xác minh'}</td>
                        <td className="align-right">{line.receivedQuantity}</td>
                        <td className="align-right">{line.qcAcceptedQuantity ?? 'Chưa xác minh'} / {line.qcRejectedQuantity ?? 'Chưa xác minh'}</td>
                      </tr>
                    ))}</tbody>
                  </table>
                </div>
              </section>
              <RequestActions
                approvalSourceId={approvalSourceId}
                busy={busy}
                comment={comment}
                detail={detail}
                isAdmin={isAdmin}
                canAllocateStockTransfer={canAllocateStockTransfer}
                isOwner={isOwner}
                isTransferSourceManager={isTransferSourceManager}
                isCentralManager={user.warehouseScopes.some((scope) =>
                  scope.assignmentRole === 'Manager'
                  && warehouses.some((warehouse) =>
                    warehouse.warehouseId === scope.warehouseId
                    && warehouse.warehouseType === 'Central',
                  ),
                )}
                warehouseScopes={user.warehouseScopes}
                onAction={runAction}
                onApprovalSourceChange={setApprovalSourceId}
                onCommentChange={setComment}
                onRejectionReasonChange={setRejectionReason}
                approvedQuantities={approvedQuantities}
                onApprovedQuantityChange={(lineId, value) =>
                  setApprovedQuantityOverrides((current) => ({ ...current, [lineId]: value }))
                }
                rejectionReason={rejectionReason}
                warehouses={allowedWarehouses}
                isSelectedSourceManager={isSelectedSourceManager}
                sourceAccepted={sourceAccepted}
                sourceRejected={sourceRejected}
                allocations={allocations}
                onAddAllocation={addAllocation}
                onUpdateAllocation={updateAllocation}
                onRemoveAllocation={removeAllocation}
                onEditDraft={startEditingDraft}
                availableStock={transferStockQuery.data?.items ?? []}
                destinationBins={destinationBins}
                onCreateStockTransfer={() => void createStockTransfer()}
                shipmentQuantities={shipmentQuantities}
                onShipmentQuantityChange={(id, value) =>
                  setShipmentQuantities((current) => ({ ...current, [id]: value }))
                }
                receiptQuantities={receiptQuantities}
                onReceiptQuantityChange={(id, value) =>
                  setReceiptQuantities((current) => ({ ...current, [id]: value }))
                }
                qualityQuantities={qualityQuantities}
                onQualityQuantityChange={(id, value) =>
                  setQualityQuantities((current) => ({ ...current, [id]: { ...current[id], ...value } }))
                }
              />
              <section className="request-detail-section request-history">
                <h3>Lịch sử xử lý</h3>
                {detail?.history.map((entry) => (
                  <div className="request-history-row" key={entry.requestHistoryId}>
                    <strong>{entry.actionName}</strong>
                    <span>{entry.userName ?? '—'} · {formatRequestDate(entry.createdAt)}{entry.warehouseId ? ` · Kho ${entry.warehouseId}` : ''}</span>
                    {entry.comment ? <p>{entry.comment}</p> : null}
                  </div>
                ))}
              </section>
            </div>
          ) : null}
        </Modal>
      ) : null}
    </div>
  )
}

interface RequestActionsProps {
  detail: RequestDetail | undefined
  isAdmin: boolean
  canAllocateStockTransfer: boolean
  isOwner: boolean
  isTransferSourceManager: boolean
  isCentralManager: boolean
  isSelectedSourceManager: boolean
  sourceAccepted: boolean
  sourceRejected: boolean
  warehouseScopes: AuthenticatedUserResponse['warehouseScopes']
  warehouses: WarehouseResponse[]
  comment: string
  rejectionReason: string
  approvalSourceId: string
  busy: boolean
  approvedQuantities: Record<number, string>
  onApprovedQuantityChange: (lineId: number, value: string) => void
  allocations: TransferAllocationDraft[]
  onAddAllocation: (requestLineId: number) => void
  onUpdateAllocation: (key: number, patch: Partial<TransferAllocationDraft>) => void
  onRemoveAllocation: (key: number) => void
  onEditDraft: () => void
  availableStock: InventoryStockPageResponse['items']
  destinationBins: RequestStockTransferAllocationOptions['destinationBins']
  onCreateStockTransfer: () => void
  shipmentQuantities: TransferQuantityDraft
  onShipmentQuantityChange: (id: number, value: string) => void
  receiptQuantities: TransferQuantityDraft
  onReceiptQuantityChange: (id: number, value: string) => void
  qualityQuantities: TransferQualityDraft
  onQualityQuantityChange: (id: number, value: Partial<TransferQualityDraft[number]>) => void
  onCommentChange: (value: string) => void
  onRejectionReasonChange: (value: string) => void
  onApprovalSourceChange: (value: string) => void
  onAction: (action: () => Promise<RequestDetail>) => Promise<boolean>
}

function RequestActions(props: RequestActionsProps) {
  const operationIds = useRef(new Map<string, string>())
  const request = props.detail?.request
  if (!request) return null
  const requestId = request.requestId
  const isPending = request.status === 'Pending'
  const isDraft = request.status === 'Draft'
  const isApproved = request.status === 'Approved'
  const isTransport = request.requestType === 'Transfer' || request.requestType === 'Inbound'
  const sourceOptions = props.isAdmin
    ? props.warehouses.filter((warehouse) => warehouse.isActive)
    : props.warehouses.filter((warehouse) =>
        warehouse.isActive
        && warehouse.warehouseType === 'Central'
        && props.warehouseScopes.some((scope) =>
          scope.warehouseId === warehouse.warehouseId && scope.assignmentRole === 'Manager',
        ),
      )
  const sourceCanRespond = props.isAdmin || props.isTransferSourceManager
  const canApprove = props.isAdmin || props.isSelectedSourceManager
  const canReject = props.isAdmin || (props.isCentralManager && isPending && isTransport)
  const canShip = props.isAdmin || props.warehouseScopes.some((scope) =>
    scope.warehouseId === request.sourceWarehouseId
      && (scope.assignmentRole === 'Manager' || scope.assignmentRole === 'Staff'),
  )
  const canReceive = props.isAdmin || props.warehouseScopes.some((scope) =>
    scope.warehouseId === request.destinationWarehouseId
      && (scope.assignmentRole === 'Manager' || scope.assignmentRole === 'Staff'),
  )
  const canQualityCheck = props.isAdmin || props.warehouseScopes.some((scope) =>
    scope.warehouseId === request.destinationWarehouseId
      && (scope.assignmentRole === 'Manager' || scope.assignmentRole === 'QualityControl'),
  )
  const transfer = props.detail?.stockTransfer
  const legacyTransferQuantitiesUnknown = transfer?.details.some((item) =>
    item.shippedQuantity === null || item.qcAcceptedQuantity === null || item.qcRejectedQuantity === null,
  ) ?? false
  const lineQuantityById = new Map((props.detail?.lines ?? []).map((line) => [line.requestLineId, line]))
  const allocationTotals = new Map<number, number>()
  for (const allocation of props.allocations) {
    const lineId = Number(allocation.requestLineId)
    allocationTotals.set(lineId, (allocationTotals.get(lineId) ?? 0) + Number(allocation.quantity || 0))
  }
  const allocationReady = (props.detail?.lines ?? []).every((line) => {
    const expected = line.approvedQuantity ?? line.quantity
    return expected > 0
      && Math.abs((allocationTotals.get(line.requestLineId) ?? 0) - expected) < 0.0005
  }) && props.allocations.length > 0

  function operationIdentity(action: string, details: unknown[]) {
    const key = JSON.stringify([requestId, action, props.comment.trim(), details])
    let operationId = operationIds.current.get(key)
    if (!operationId) {
      operationId = crypto.randomUUID()
      operationIds.current.set(key, operationId)
    }
    return { key, operationId }
  }

  function runShipment() {
    if (!transfer) return
    const details = transfer.details
      .map((item) => ({
        transferDetailId: item.transferDetailId,
        quantity: Number(props.shipmentQuantities[item.transferDetailId] || 0),
      }))
      .filter((item) => item.quantity > 0)
    if (details.length === 0) return
    const operation = operationIdentity('shipment', details)
    void props.onAction(() => requestApi.ship(requestId, {
      operationId: operation.operationId,
      comment: props.comment.trim(),
      details,
    })).then((succeeded) => {
      if (succeeded) operationIds.current.delete(operation.key)
    })
  }

  function runReceipt() {
    if (!transfer) return
    const details = transfer.details
      .map((item) => ({
        transferDetailId: item.transferDetailId,
        quantity: Number(props.receiptQuantities[item.transferDetailId] || 0),
      }))
      .filter((item) => item.quantity > 0)
    if (details.length === 0) return
    const operation = operationIdentity('receipt', details)
    void props.onAction(() => requestApi.receive(requestId, {
      operationId: operation.operationId,
      comment: props.comment.trim(),
      details,
    })).then((succeeded) => {
      if (succeeded) operationIds.current.delete(operation.key)
    })
  }

  function runQuality() {
    if (!transfer) return
    const details = transfer.details
      .map((item) => ({
        transferDetailId: item.transferDetailId,
        qcAcceptedQuantity: Number(props.qualityQuantities[item.transferDetailId]?.accepted || 0),
        qcRejectedQuantity: Number(props.qualityQuantities[item.transferDetailId]?.rejected || 0),
      }))
      .filter((item) => item.qcAcceptedQuantity > 0 || item.qcRejectedQuantity > 0)
    if (details.length === 0) return
    const operation = operationIdentity('quality', details)
    void props.onAction(() => requestApi.recordQuality(requestId, {
      operationId: operation.operationId,
      comment: props.comment.trim(),
      details,
    })).then((succeeded) => {
      if (succeeded) operationIds.current.delete(operation.key)
    })
  }

  return (
    <div className="request-actions">
      <label className="form-field"><span>Ghi chú thao tác</span><input maxLength={500} onChange={(event) => props.onCommentChange(event.target.value)} value={props.comment} /></label>
      {isDraft && (props.isAdmin || props.isOwner) ? (
        <>
          <PermissionButton disabled={props.busy} onClick={props.onEditDraft} permissionCode="requests.update" type="button">Chỉnh sửa bản nháp</PermissionButton>
          <PermissionButton disabled={props.busy} onClick={() => void props.onAction(() => requestApi.submit(request.requestId, props.comment))} permissionCode="requests.submit" type="button">Gửi duyệt</PermissionButton>
        </>
      ) : null}
      {isPending && canApprove ? (
        <>
          {isTransport ? (
            <label className="form-field"><span>Kho nguồn được duyệt</span>
              <select onChange={(event) => props.onApprovalSourceChange(event.target.value)} required value={props.approvalSourceId}>
                <option value="">Chọn kho nguồn</option>
                {sourceOptions.filter((warehouse) => warehouse.warehouseId !== request.destinationWarehouseId).map((warehouse) => <option key={warehouse.warehouseId} value={warehouse.warehouseId}>{warehouse.warehouseCode} — {warehouse.warehouseName}</option>)}
              </select>
            </label>
          ) : null}
          {isTransport ? (
            <div className="table-scroll">
              <table className="data-table">
                <thead><tr><th>Sản phẩm</th><th>Yêu cầu</th><th>Phê duyệt</th></tr></thead>
                <tbody>{props.detail?.lines.map((line) => (
                  <tr key={line.requestLineId}>
                    <td>{line.sku} — {line.productName}</td>
                    <td>{line.quantity} {line.unitCode}</td>
                    <td><input
                      aria-label={`Số lượng duyệt ${line.sku}`}
                      max={line.quantity}
                      min="0.001"
                      onChange={(event) => props.onApprovedQuantityChange(line.requestLineId, event.target.value)}
                      step="0.001"
                      type="number"
                      value={props.approvedQuantities[line.requestLineId] ?? String(line.quantity)}
                    /></td>
                  </tr>
                ))}</tbody>
              </table>
            </div>
          ) : null}
          <PermissionButton
            disabled={props.busy || (isTransport && !props.approvalSourceId)}
            permissionCode="requests.approve"
            onClick={() => void props.onAction(() => requestApi.approve(
              request.requestId,
              props.approvalSourceId ? Number(props.approvalSourceId) : null,
              props.comment,
              isTransport
                ? props.detail?.lines.map((line) => ({
                    requestLineId: line.requestLineId,
                    approvedQuantity: Number(props.approvedQuantities[line.requestLineId] ?? line.quantity),
                  }))
                : undefined,
            ))}
            type="button"
          >Duyệt yêu cầu</PermissionButton>
        </>
      ) : null}
      {isPending && canReject ? (
        <>
          <label className="form-field"><span>Lý do từ chối</span><input maxLength={500} onChange={(event) => props.onRejectionReasonChange(event.target.value)} value={props.rejectionReason} /></label>
          <PermissionButton disabled={props.busy || !props.rejectionReason.trim()} onClick={() => void props.onAction(() => requestApi.reject(request.requestId, props.rejectionReason))} permissionCode="requests.reject" type="button">Từ chối</PermissionButton>
        </>
      ) : null}
      {isApproved && isTransport && sourceCanRespond && !props.sourceAccepted && !props.sourceRejected ? (
        <>
          <label className="form-field"><span>Lý do từ chối điều chuyển</span><input maxLength={500} onChange={(event) => props.onRejectionReasonChange(event.target.value)} value={props.rejectionReason} /></label>
          <PermissionButton disabled={props.busy} onClick={() => void props.onAction(() => requestApi.transferResponse(request.requestId, true, props.comment))} permissionCode="requests.transfer-response" type="button">Chấp nhận điều chuyển</PermissionButton>
          <PermissionButton disabled={props.busy || !props.rejectionReason.trim()} onClick={() => void props.onAction(() => requestApi.transferResponse(request.requestId, false, props.rejectionReason))} permissionCode="requests.transfer-response" type="button">Từ chối điều chuyển</PermissionButton>
        </>
      ) : null}
      {props.sourceRejected && isTransport && props.isAdmin ? (
        <>
          <label className="form-field"><span>Kho nguồn thay thế</span>
            <select onChange={(event) => props.onApprovalSourceChange(event.target.value)} value={props.approvalSourceId}>
              <option value="">Chọn kho nguồn mới</option>
              {props.warehouses.filter((warehouse) => warehouse.isActive && warehouse.warehouseId !== request.destinationWarehouseId).map((warehouse) => <option key={warehouse.warehouseId} value={warehouse.warehouseId}>{warehouse.warehouseCode} — {warehouse.warehouseName}</option>)}
            </select>
          </label>
          <PermissionButton disabled={props.busy || !props.approvalSourceId || !props.comment.trim()} onClick={() => void props.onAction(() => requestApi.changeSource(request.requestId, Number(props.approvalSourceId), props.comment))} permissionCode="requests.change-source" type="button">Chọn kho khác và gửi lại</PermissionButton>
        </>
      ) : null}
      {isApproved && isTransport && props.canAllocateStockTransfer && props.sourceAccepted && !transfer ? (
        <section className="request-transfer-allocation">
          <h3>Phân bổ phiếu điều chuyển</h3>
          <p>Phân bổ đủ số lượng đã duyệt cho từng lô và vị trí. Tạo phiếu không ghi xuất/nhập kho.</p>
          {(props.detail?.lines ?? []).map((line) => (
            <div key={line.requestLineId}>
              <strong>{line.sku} — {line.productName}: {line.approvedQuantity ?? line.quantity} {line.unitCode} đã duyệt</strong>
              <button onClick={() => props.onAddAllocation(line.requestLineId)} type="button">Thêm phân bổ</button>
            </div>
          ))}
          {props.allocations.map((allocation) => {
            const line = lineQuantityById.get(Number(allocation.requestLineId))
            const stockOptions = props.availableStock.filter((stock) => stock.productId === line?.productId)
            return (
              <div className="request-line-row" key={allocation.key}>
                <label className="form-field"><span>Dòng yêu cầu</span>
                  <select onChange={(event) => props.onUpdateAllocation(allocation.key, { requestLineId: event.target.value })} value={allocation.requestLineId}>
                    {(props.detail?.lines ?? []).map((item) => <option key={item.requestLineId} value={item.requestLineId}>{item.sku} — {item.productName}</option>)}
                  </select>
                </label>
                <label className="form-field"><span>Lô / ô nguồn</span>
                  <select onChange={(event) => props.onUpdateAllocation(allocation.key, { stockKey: event.target.value })} required value={allocation.stockKey}>
                    <option value="">Chọn tồn khả dụng</option>
                    {stockOptions.map((stock) => <option key={`${stock.lotId}:${stock.binId}`} value={`${stock.lotId}:${stock.binId}`}>{stock.lotCode} / {stock.binCode} · còn {stock.quantityAvailable}</option>)}
                  </select>
                </label>
                <label className="form-field"><span>Ô đích</span>
                  <select onChange={(event) => props.onUpdateAllocation(allocation.key, { destinationBinId: event.target.value })} required value={allocation.destinationBinId}>
                    <option value="">Chọn ô nhận</option>
                    {props.destinationBins.map((bin) => <option key={bin.binId} value={bin.binId}>{bin.binCode}</option>)}
                  </select>
                </label>
                <label className="form-field"><span>Số lượng</span>
                  <input min="0.001" onChange={(event) => props.onUpdateAllocation(allocation.key, { quantity: event.target.value })} step="0.001" type="number" value={allocation.quantity} />
                </label>
                <button onClick={() => props.onRemoveAllocation(allocation.key)} type="button">Xóa phân bổ</button>
              </div>
            )
          })}
          <button
            disabled={props.busy || !allocationReady || props.allocations.some((item) =>
              !item.stockKey || !item.destinationBinId || Number(item.quantity) <= 0,
            )}
            onClick={props.onCreateStockTransfer}
            type="button"
          >Tạo phiếu điều chuyển</button>
        </section>
      ) : null}
      {transfer ? (
        <section className="request-transfer-operations">
          <h3>Phiếu {transfer.transferNumber} · {transfer.status}</h3>
          {legacyTransferQuantitiesUnknown ? (
            <p role="alert">Dữ liệu điều chuyển cũ chưa có số lượng thực xuất/QC được xác minh. Cần đối soát trước khi tiếp tục xử lý.</p>
          ) : null}
          <div className="table-scroll">
            <table className="data-table">
              <thead><tr><th>Sản phẩm / lô</th><th>Bin nguồn → đích</th><th>Duyệt</th><th>Xuất</th><th>Nhận</th><th>QC đạt / lỗi</th></tr></thead>
              <tbody>{transfer.details.map((item) => (
                <tr key={item.transferDetailId}>
                  <td>{item.sku} / {item.lotCode}</td>
                  <td>{item.sourceBinCode} → {item.destinationBinCode}</td>
                  <td>{item.requestedQuantity}</td>
                  <td>{item.shippedQuantity ?? 'Chưa xác minh'}</td>
                  <td>{item.receivedQuantity}</td>
                  <td>{item.qcAcceptedQuantity ?? 'Chưa xác minh'} / {item.qcRejectedQuantity ?? 'Chưa xác minh'}</td>
                </tr>
              ))}</tbody>
            </table>
          </div>
          {canShip && !legacyTransferQuantitiesUnknown && transfer.status !== 'Completed' ? (
            <>
              <h4>Xác nhận xuất thực tế</h4>
              {transfer.details.map((item) => {
                const remainingQuantity = item.requestedQuantity - (item.shippedQuantity ?? 0)
                return (
                  <label className="form-field" key={item.transferDetailId}>
                    <span>{item.sku} · {item.lotCode} · còn phải xuất {remainingQuantity}</span>
                    <input
                      max={remainingQuantity}
                      min="0"
                      onChange={(event) => props.onShipmentQuantityChange(item.transferDetailId, event.target.value)}
                      step="0.001"
                      type="number"
                      value={props.shipmentQuantities[item.transferDetailId] ?? ''}
                    />
                  </label>
                )
              })}
              <PermissionButton disabled={props.busy || !Object.values(props.shipmentQuantities).some((value) => Number(value) > 0)} onClick={runShipment} permissionCode="requests.ship" type="button">Ghi nhận xuất đợt này</PermissionButton>
            </>
          ) : null}
          {canReceive && !legacyTransferQuantitiesUnknown && transfer.status !== 'Completed' ? (
            <>
              <h4>Xác nhận số lượng thực nhận</h4>
              {transfer.details.map((item) => {
                const inTransitQuantity = (item.shippedQuantity ?? 0) - item.receivedQuantity
                return (
                  <label className="form-field" key={item.transferDetailId}>
                    <span>{item.sku} · {item.lotCode} · đang giao {inTransitQuantity}</span>
                    <input
                      max={inTransitQuantity}
                      min="0"
                      onChange={(event) => props.onReceiptQuantityChange(item.transferDetailId, event.target.value)}
                      step="0.001"
                      type="number"
                      value={props.receiptQuantities[item.transferDetailId] ?? ''}
                    />
                  </label>
                )
              })}
              <PermissionButton disabled={props.busy || !Object.values(props.receiptQuantities).some((value) => Number(value) > 0)} onClick={runReceipt} permissionCode="requests.receive" type="button">Xác nhận nhận đợt này</PermissionButton>
            </>
          ) : null}
          {canQualityCheck && !legacyTransferQuantitiesUnknown && transfer.status !== 'Completed' ? (
            <>
              <h4>Kiểm tra chất lượng (chỉ lượng đạt mới tăng tồn khả dụng)</h4>
              {transfer.details.map((item) => {
                const unclassified = item.receivedQuantity - (item.qcAcceptedQuantity ?? 0) - (item.qcRejectedQuantity ?? 0)
                return (
                  <div className="request-line-row" key={item.transferDetailId}>
                    <span>{item.sku} · {item.lotCode} · chờ QC {unclassified}</span>
                    <label className="form-field"><span>Đạt</span><input
                      max={unclassified}
                      min="0"
                      onChange={(event) => props.onQualityQuantityChange(item.transferDetailId, { accepted: event.target.value })}
                      step="0.001"
                      type="number"
                      value={props.qualityQuantities[item.transferDetailId]?.accepted ?? ''}
                    /></label>
                    <label className="form-field"><span>Lỗi / từ chối</span><input
                      max={unclassified}
                      min="0"
                      onChange={(event) => props.onQualityQuantityChange(item.transferDetailId, { rejected: event.target.value })}
                      step="0.001"
                      type="number"
                      value={props.qualityQuantities[item.transferDetailId]?.rejected ?? ''}
                    /></label>
                  </div>
                )
              })}
              <PermissionButton disabled={props.busy || !Object.values(props.qualityQuantities).some((value) => Number(value.accepted) > 0 || Number(value.rejected) > 0)} onClick={runQuality} permissionCode="requests.quality" type="button">Lưu kết quả QC</PermissionButton>
            </>
          ) : null}
        </section>
      ) : null}
      {isApproved && !isTransport && props.isAdmin ? (
        <PermissionButton disabled={props.busy} onClick={() => void props.onAction(() => requestApi.start(request.requestId, props.comment))} permissionCode="requests.start" type="button">Bắt đầu xử lý</PermissionButton>
      ) : null}
      {(isDraft || isPending || isApproved) && !transfer && (props.isOwner || props.isAdmin) ? (
        <PermissionButton disabled={props.busy} onClick={() => void props.onAction(() => requestApi.cancel(request.requestId, props.comment))} permissionCode="requests.cancel" type="button">Hủy yêu cầu</PermissionButton>
      ) : null}
      {isApproved && !transfer ? (
        <p className="request-stock-note">Phê duyệt và tạo phiếu không ghi tồn; xuất thực tế và QC nhận được lưu theo từng đợt.</p>
      ) : null}
    </div>
  )
}

export default RequestsPage
