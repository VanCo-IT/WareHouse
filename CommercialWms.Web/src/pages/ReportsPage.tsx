import { useEffect, useMemo, useState } from 'react'
import { DataTable, ErrorBanner, Icon, PageHeading } from '../components/Ui'
import { PermissionButton } from '../components/PermissionButton'
import type { TableColumn } from '../components/Ui'
import { useApiQuery } from '../hooks/useApiQuery'
import { getErrorMessage } from '../services/apiClient'
import { apiRoutes } from '../services/catalogApi'
import { inventoryApi } from '../services/inventoryApi'
import { customerRoutes } from '../services/customerApi'
import { reportsApi } from '../services/reportsApi'
import { warehouseRoutes } from '../services/warehouseApi'
import type {
  CustomerResponse,
  InventoryStockPageResponse,
  InventoryTransactionPageResponse,
  ProductResponse,
  SupplierResponse,
  WarehouseResponse,
} from '../types/contracts'
import type {
  ExpiryAlertRow,
  ReceiptReportResponse,
  ReportOverviewResponse,
  ShipmentReportResponse,
  SlowMovingRow,
  StockAlertRow,
  StockCountReportRow,
} from '../types/reports'
import './ReportsPage.css'

type ReportKey =
  | 'overview'
  | 'receipts'
  | 'shipments'
  | 'stock'
  | 'movements'
  | 'stock-alerts'
  | 'expiry-alerts'
  | 'slow-moving'
  | 'stock-counts'

type ReportResult =
  | { kind: 'overview'; overview: ReportOverviewResponse; stock: InventoryStockPageResponse }
  | { kind: 'receipts'; response: ReceiptReportResponse }
  | { kind: 'shipments'; response: ShipmentReportResponse }
  | { kind: 'stock'; response: InventoryStockPageResponse }
  | { kind: 'movements'; response: InventoryTransactionPageResponse }
  | { kind: 'stock-alerts'; response: { items: StockAlertRow[]; page: number; pageSize: number; totalCount: number } }
  | { kind: 'expiry-alerts'; response: { items: ExpiryAlertRow[]; page: number; pageSize: number; totalCount: number } }
  | { kind: 'slow-moving'; response: { items: SlowMovingRow[]; page: number; pageSize: number; totalCount: number } }
  | { kind: 'stock-counts'; response: { items: StockCountReportRow[]; page: number; pageSize: number; totalCount: number } }

interface DisplayRow {
  key: string
  cells: string[]
}

const PAGE_SIZE = 25
const reportOptions: { key: ReportKey; label: string }[] = [
  { key: 'overview', label: 'Tổng quan hoạt động kho' },
  { key: 'receipts', label: 'Báo cáo nhập kho' },
  { key: 'shipments', label: 'Báo cáo xuất kho' },
  { key: 'stock', label: 'Tồn kho theo số lượng' },
  { key: 'movements', label: 'Lịch sử nhập – xuất – điều chỉnh' },
  { key: 'stock-alerts', label: 'Cảnh báo tồn Min / Max / Safety' },
  { key: 'expiry-alerts', label: 'Cảnh báo hạn sử dụng' },
  { key: 'slow-moving', label: 'Hàng chậm luân chuyển' },
  { key: 'stock-counts', label: 'Kiểm kê và chênh lệch' },
]

const reportGroups: { label: string; keys: ReportKey[] }[] = [
  { label: 'Hoạt động', keys: ['overview', 'receipts', 'shipments'] },
  { label: 'Tồn kho', keys: ['stock', 'movements', 'stock-alerts', 'expiry-alerts', 'slow-moving'] },
  { label: 'Kiểm tra', keys: ['stock-counts'] },
]

const EMPTY_PRODUCTS: ProductResponse[] = []
const EMPTY_WAREHOUSES: WarehouseResponse[] = []
const EMPTY_SUPPLIERS: SupplierResponse[] = []
const EMPTY_CUSTOMERS: CustomerResponse[] = []

function formatQuantity(value: number | null | undefined) {
  return value == null ? '—' : new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 3 }).format(value)
}

function formatDate(value: string | null | undefined) {
  if (!value) return 'Chưa ghi nhận'
  const parsed = new Date(value)
  return Number.isNaN(parsed.getTime())
    ? value
    : new Intl.DateTimeFormat('vi-VN', { dateStyle: 'medium', timeStyle: 'short' }).format(parsed)
}

function makeRows(report: ReportResult): { headings: string[]; rows: DisplayRow[] } {
  switch (report.kind) {
    case 'overview':
      return {
        headings: ['Kho', 'Vị trí', 'SKU', 'Sản phẩm', 'Lô', 'Tồn thực tế', 'Đã giữ', 'Khả dụng'],
        rows: report.stock.items.map((row) => ({
          key: String(row.balanceId),
          cells: [
            row.warehouseCode,
            row.binCode,
            row.sku,
            row.productName,
            row.lotCode,
            formatQuantity(row.quantityOnHand),
            formatQuantity(row.quantityReserved),
            formatQuantity(row.quantityAvailable),
          ],
        })),
      }
    case 'receipts':
      return {
        headings: ['Ngày nhận', 'Phiếu nhập', 'Đơn mua', 'Nhà cung cấp', 'Kho', 'SKU / Sản phẩm', 'Đơn vị', 'Đã nhận', 'Chấp nhận', 'Từ chối', 'Trạng thái'],
        rows: report.response.items.map((row) => ({
          key: `${row.goodsReceiptId}-${row.productId}`,
          cells: [
            formatDate(row.receivedAt),
            row.receiptNumber,
            row.poNumber,
            `${row.supplierCode} · ${row.supplierName}`,
            row.warehouseCode,
            `${row.sku} · ${row.productName}`,
            row.unitCode,
            formatQuantity(row.receivedQuantity),
            formatQuantity(row.acceptedQuantity),
            formatQuantity(row.rejectedQuantity),
            row.status,
          ],
        })),
      }
    case 'shipments':
      return {
        headings: ['Ngày xuất', 'Phiếu giao', 'Đơn bán', 'Khách hàng', 'Kho', 'SKU / Sản phẩm', 'Đơn vị', 'Đã xuất', 'Trạng thái'],
        rows: report.response.items.map((row) => ({
          key: `${row.deliveryId}-${row.productId}`,
          cells: [
            formatDate(row.shippedAt),
            row.deliveryNumber,
            row.salesOrderNumber,
            `${row.customerCode} · ${row.customerName}`,
            row.warehouseCode,
            `${row.sku} · ${row.productName}`,
            row.unitCode,
            formatQuantity(row.shippedQuantity),
            row.deliveryStatus,
          ],
        })),
      }
    case 'stock':
      return {
        headings: ['Kho', 'Vị trí', 'SKU / Sản phẩm', 'Lô', 'Hạn dùng', 'Tồn thực tế', 'Đã giữ', 'Khả dụng'],
        rows: report.response.items.map((row) => ({
          key: String(row.balanceId),
          cells: [
            row.warehouseCode,
            row.locationCode + ' / ' + row.binCode,
            `${row.sku} · ${row.productName}`,
            row.lotCode,
            row.expiryDate ?? '—',
            formatQuantity(row.quantityOnHand),
            formatQuantity(row.quantityReserved),
            formatQuantity(row.quantityAvailable),
          ],
        })),
      }
    case 'movements':
      return {
        headings: ['Thời điểm', 'Loại giao dịch', 'Kho', 'Vị trí', 'SKU / Sản phẩm', 'Lô', 'Thay đổi', 'Chứng từ', 'Ghi chú'],
        rows: report.response.items.map((row) => ({
          key: String(row.transactionId),
          cells: [
            formatDate(row.occurredAt),
            row.transactionType,
            row.warehouseCode,
            row.binCode ?? '—',
            `${row.sku} · ${row.productName}`,
            row.lotCode,
            formatQuantity(row.quantityChange),
            row.referenceType ? `${row.referenceType} #${row.referenceId ?? ''}` : '—',
            row.note ?? '—',
          ],
        })),
      }
    case 'stock-alerts':
      return {
        headings: ['Cảnh báo', 'Cơ sở tồn', 'Kho', 'SKU / Sản phẩm', 'Số lượng', 'Ngưỡng'],
        rows: report.response.items.map((row, index) => ({
          key: `${row.alertType}-${row.productId}-${row.warehouseId}-${index}`,
          cells: [
            row.alertType,
            row.quantityBasis,
            row.warehouseCode,
            `${row.sku} · ${row.productName}`,
            formatQuantity(row.quantity),
            formatQuantity(row.threshold),
          ],
        })),
      }
    case 'expiry-alerts':
      return {
        headings: ['Cảnh báo', 'Hạn dùng', 'Còn / quá hạn (ngày)', 'Kho', 'SKU / Sản phẩm', 'Lô', 'Cơ sở tồn', 'Tồn', 'Đã giữ', 'Khả dụng'],
        rows: report.response.items.map((row) => ({
          key: `${row.lotId}-${row.warehouseId}`,
          cells: [
            row.alertType,
            row.expiryDate,
            formatQuantity(row.daysUntilExpiry),
            row.warehouseCode,
            `${row.sku} · ${row.productName}`,
            row.lotCode,
            row.quantityBasis,
            formatQuantity(row.quantityOnHand),
            formatQuantity(row.quantityReserved),
            formatQuantity(row.quantityAvailable),
          ],
        })),
      }
    case 'slow-moving':
      return {
        headings: ['Kho', 'SKU / Sản phẩm', 'Lô', 'Tồn thực tế', 'Đã giữ', 'Khả dụng', 'Lần biến động gần nhất', 'Ngày không biến động'],
        rows: report.response.items.map((row) => ({
          key: `${row.lotId}-${row.warehouseId}`,
          cells: [
            row.warehouseCode,
            `${row.sku} · ${row.productName}`,
            row.lotCode,
            formatQuantity(row.quantityOnHand),
            formatQuantity(row.quantityReserved),
            formatQuantity(row.quantityAvailable),
            formatDate(row.lastNonTransferMovementAt),
            formatQuantity(row.daysSinceLastMovement),
          ],
        })),
      }
    case 'stock-counts':
      return {
        headings: ['Ngày kiểm kê', 'Phiếu kiểm kê', 'Kho', 'Vị trí', 'SKU / Sản phẩm', 'Lô', 'Tồn hệ thống', 'Thực tế', 'Chênh lệch', 'Trạng thái'],
        rows: report.response.items.map((row) => ({
          key: String(row.stockCountDetailId),
          cells: [
            formatDate(row.countDate),
            row.stockCountNumber,
            row.warehouseCode,
            row.binCode,
            `${row.sku} · ${row.productName}`,
            row.lotCode,
            formatQuantity(row.systemQuantity),
            formatQuantity(row.actualQuantity),
            formatQuantity(row.differenceQuantity),
            row.status,
          ],
        })),
      }
  }
}

function pageInfo(report: ReportResult) {
  if (report.kind === 'overview') {
    return { page: report.stock.page, pageSize: report.stock.pageSize, totalCount: report.stock.totalCount }
  }
  return report.response
}

function getSummary(report: ReportResult) {
  switch (report.kind) {
    case 'overview':
      return [
        `Phiếu nhập đã ghi nhận: ${report.overview.postedReceiptCount}`,
        `Phiếu giao đã xuất: ${report.overview.shippedDeliveryCount}`,
        `Số dòng tồn kho: ${report.overview.inventoryBalanceCount}`,
        'Tồn kho hiện tại (không phụ thuộc khoảng ngày), hiển thị OnHand / Reserved / Available',
      ]
    case 'receipts':
      return report.response.quantitiesByUnit.map((item) =>
        `${item.unitCode}: nhận ${formatQuantity(item.receivedQuantity)} · đạt ${formatQuantity(item.acceptedQuantity)} · từ chối ${formatQuantity(item.rejectedQuantity)}`)
    case 'shipments':
      return report.response.quantitiesByUnit.map((item) =>
        `${item.unitCode}: thực xuất ${formatQuantity(item.shippedQuantity)}`)
    case 'stock':
      return [
        `OnHand: ${formatQuantity(report.response.totalOnHand)}`,
        `Reserved: ${formatQuantity(report.response.totalReserved)}`,
        `Available: ${formatQuantity(report.response.totalAvailable)}`,
      ]
    case 'movements':
      return ['TransferIn / TransferOut là luân chuyển nội bộ, được giữ riêng theo loại giao dịch.']
    case 'stock-alerts':
      return ['Chỉ so sánh theo cơ sở tồn đã chọn; cảnh báo dựa trên chính sách tồn kho theo sản phẩm/kho.']
    case 'expiry-alerts':
      return ['Ngày hết hạn và số lượng lấy từ lô thực tế; lô hết hạn được tách khỏi lô sắp hết hạn.']
    case 'slow-moving':
      return ['Định nghĩa hiện tại: còn tồn dương và không có biến động ngoài chuyển kho trong ngưỡng ngày đã chọn.']
    case 'stock-counts':
      return ['Chỉ hiển thị phiếu Completed; chênh lệch là giá trị từ chi tiết kiểm kê, không đồng nghĩa đã điều chỉnh tồn.']
  }
}

function exportCsv(headings: string[], rows: DisplayRow[], report: ReportKey) {
  const escape = (value: string) => {
    const safeValue = /^[\s]*[=+\-@]/.test(value) ? `'${value}` : value
    return `"${safeValue.replaceAll('"', '""')}"`
  }
  const content = [headings, ...rows.map((row) => row.cells)].map((row) => row.map(escape).join(',')).join('\r\n')
  const blob = new Blob(['\uFEFF', content], { type: 'text/csv;charset=utf-8' })
  const url = URL.createObjectURL(blob)
  const anchor = document.createElement('a')
  anchor.href = url
  anchor.download = `commercial-wms-${report}-page.csv`
  anchor.click()
  URL.revokeObjectURL(url)
}

function ReportsPage() {
  const [report, setReport] = useState<ReportKey>('overview')
  const [fromDate, setFromDate] = useState('')
  const [toDate, setToDate] = useState('')
  const [warehouseId, setWarehouseId] = useState('')
  const [productId, setProductId] = useState('')
  const [supplierId, setSupplierId] = useState('')
  const [customerId, setCustomerId] = useState('')
  const [status, setStatus] = useState('')
  const [quantityBasis, setQuantityBasis] = useState<'OnHand' | 'Available'>('Available')
  const [expiryWithinDays, setExpiryWithinDays] = useState('30')
  const [inactiveDays, setInactiveDays] = useState('90')
  const [page, setPage] = useState(1)
  const [updatedAt, setUpdatedAt] = useState<Date | null>(null)
  const [queryState, setQueryState] = useState<{
    key: string
    result: ReportResult | null
    error: string | null
  } | null>(null)
  const [reloadVersion, setReloadVersion] = useState(0)
  const productsQuery = useApiQuery<ProductResponse[]>(apiRoutes.products)
  const warehousesQuery = useApiQuery<WarehouseResponse[]>(warehouseRoutes.warehouses)
  const suppliersQuery = useApiQuery<SupplierResponse[]>(apiRoutes.suppliers)
  const customersQuery = useApiQuery<CustomerResponse[]>(customerRoutes.customers)
  const products = productsQuery.data ?? EMPTY_PRODUCTS
  const warehouses = warehousesQuery.data ?? EMPTY_WAREHOUSES
  const suppliers = suppliersQuery.data ?? EMPTY_SUPPLIERS
  const customers = customersQuery.data ?? EMPTY_CUSTOMERS
  const parsedWarehouseId = warehouseId ? Number(warehouseId) : undefined
  const parsedProductId = productId ? Number(productId) : undefined
  const parsedSupplierId = supplierId ? Number(supplierId) : undefined
  const parsedCustomerId = customerId ? Number(customerId) : undefined
  const queryKey = JSON.stringify([
    report,
    fromDate,
    toDate,
    parsedWarehouseId,
    parsedProductId,
    parsedSupplierId,
    parsedCustomerId,
    status,
    quantityBasis,
    expiryWithinDays,
    inactiveDays,
    page,
    reloadVersion,
  ])

  useEffect(() => {
    let active = true
    const filters = {
      fromDate: fromDate || undefined,
      toDate: toDate || undefined,
      warehouseId: parsedWarehouseId,
      productId: parsedProductId,
    }

    async function load() {
      try {
        let next: ReportResult
        switch (report) {
          case 'overview': {
            const [overview, stock] = await Promise.all([
              reportsApi.overview(filters),
              inventoryApi.stock({ warehouseId: parsedWarehouseId, productId: parsedProductId, page, pageSize: PAGE_SIZE }),
            ])
            next = { kind: 'overview', overview, stock }
            break
          }
          case 'receipts':
            next = { kind: 'receipts', response: await reportsApi.receipts({
              ...filters, supplierId: parsedSupplierId, status: status || undefined, page, pageSize: PAGE_SIZE,
            }) }
            break
          case 'shipments':
            next = { kind: 'shipments', response: await reportsApi.shipments({
              ...filters, customerId: parsedCustomerId, status: status || undefined, page, pageSize: PAGE_SIZE,
            }) }
            break
          case 'stock':
            next = { kind: 'stock', response: await inventoryApi.stock({
              warehouseId: parsedWarehouseId, productId: parsedProductId, page, pageSize: PAGE_SIZE,
            }) }
            break
          case 'movements':
            next = { kind: 'movements', response: await inventoryApi.transactions({
              ...filters, page, pageSize: PAGE_SIZE,
            }) }
            break
          case 'stock-alerts':
            next = { kind: 'stock-alerts', response: await reportsApi.stockAlerts({
              ...filters, quantityBasis, page, pageSize: PAGE_SIZE,
            }) }
            break
          case 'expiry-alerts':
            next = { kind: 'expiry-alerts', response: await reportsApi.expiryAlerts({
              warehouseId: parsedWarehouseId,
              productId: parsedProductId,
              expiryWithinDays: Number(expiryWithinDays),
              quantityBasis,
              page,
              pageSize: PAGE_SIZE,
            }) }
            break
          case 'slow-moving':
            next = { kind: 'slow-moving', response: await reportsApi.slowMoving({
              warehouseId: parsedWarehouseId,
              productId: parsedProductId,
              inactiveDays: Number(inactiveDays),
              page,
              pageSize: PAGE_SIZE,
            }) }
            break
          case 'stock-counts':
            next = { kind: 'stock-counts', response: await reportsApi.stockCounts({
              ...filters, status: status || undefined, page, pageSize: PAGE_SIZE,
            }) }
            break
        }
        if (active) setQueryState({ key: queryKey, result: next, error: null })
        if (active) setUpdatedAt(new Date())
      } catch (reason) {
        if (active) setQueryState({ key: queryKey, result: null, error: getErrorMessage(reason) })
      }
    }

    void load()
    return () => { active = false }
  }, [
    report,
    fromDate,
    toDate,
    parsedWarehouseId,
    parsedProductId,
    parsedSupplierId,
    parsedCustomerId,
    status,
    quantityBasis,
    expiryWithinDays,
    inactiveDays,
    page,
    reloadVersion,
    queryKey,
  ])

  const result = queryState?.key === queryKey ? queryState.result : null
  const error = queryState?.key === queryKey ? queryState.error : null
  const loading = queryState?.key !== queryKey
  const table = useMemo(() => result ? makeRows(result) : { headings: [], rows: [] }, [result])
  const columns: TableColumn<DisplayRow>[] = table.headings.map((heading, index) => ({
    key: `${index}-${heading}`,
    title: heading,
    render: (row) => row.cells[index] ?? '—',
  }))
  const info = result ? pageInfo(result) : null
  const pageCount = info ? Math.max(1, Math.ceil(info.totalCount / info.pageSize)) : 1
  const summary = result ? getSummary(result) : []

  function updateReport(value: ReportKey) {
    setReport(value)
    setStatus('')
    setPage(1)
  }

  function updateFilter<T>(setter: (value: T) => void, value: T) {
    setter(value)
    setPage(1)
  }

  function clearFilters() {
    setFromDate('')
    setToDate('')
    setWarehouseId('')
    setProductId('')
    setSupplierId('')
    setCustomerId('')
    setStatus('')
    setQuantityBasis('Available')
    setExpiryWithinDays('30')
    setInactiveDays('90')
    setPage(1)
  }

  const appliedFilters = [
    warehouseId ? warehouses.find((item) => item.warehouseId === parsedWarehouseId)?.warehouseCode : null,
    productId ? products.find((item) => item.productId === parsedProductId)?.sku : null,
    fromDate ? `Từ ${fromDate}` : null,
    toDate ? `Đến ${toDate}` : null,
    report === 'receipts' && supplierId ? suppliers.find((item) => item.supplierId === parsedSupplierId)?.supplierCode : null,
    report === 'shipments' && customerId ? customers.find((item) => item.customerId === parsedCustomerId)?.customerCode : null,
  ].filter((item): item is string => Boolean(item))

  return (
    <div className="wms-page reports-page">
      <PageHeading
        description="Báo cáo truy vấn dữ liệu chứng từ và tồn kho đã ghi nhận; không bao gồm chứng từ nháp/hủy và không tính giá trị tiền."
        eyebrow="Phân tích vận hành"
        title="Báo cáo kho"
      />

      <section className="report-navigation-panel" aria-label="Chọn loại báo cáo">
        <div className="report-navigation-heading">
          <div>
            <span>TRUNG TÂM PHÂN TÍCH</span>
            <strong>{reportOptions.find((option) => option.key === report)?.label ?? 'Báo cáo kho'}</strong>
          </div>
          <span className="report-live-state">
            <i />
            {loading ? 'Đang truy vấn' : updatedAt ? `Cập nhật ${updatedAt.toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit' })}` : 'Dữ liệu trực tiếp'}
          </span>
        </div>
        <div className="report-tabs">
          {reportGroups.map((group) => (
            <div className="report-tab-group" key={group.label}>
              <span>{group.label}</span>
              <div>
                {group.keys.map((key) => {
                  const option = reportOptions.find((item) => item.key === key)
                  return option ? (
                    <button
                      aria-pressed={report === key}
                      className={report === key ? 'is-active' : ''}
                      key={key}
                      onClick={() => updateReport(key)}
                      type="button"
                    >
                      {option.label}
                    </button>
                  ) : null
                })}
              </div>
            </div>
          ))}
        </div>
      </section>

      <section className="panel report-filter-panel">
        <div className="report-filter-heading">
          <div>
            <span className="report-filter-icon"><Icon name="inventory" size={16} /></span>
            <strong>Điều kiện báo cáo</strong>
          </div>
          <div className="report-filter-actions">
            {appliedFilters.length > 0 ? (
              <div className="report-filter-chips">
                {appliedFilters.map((item) => <span key={item}>{item}</span>)}
              </div>
            ) : (
              <span className="report-filter-empty">Chưa áp dụng bộ lọc riêng</span>
            )}
            <button className="btn btn-small btn-secondary" disabled={appliedFilters.length === 0} onClick={clearFilters} type="button">
              Xóa bộ lọc
            </button>
          </div>
        </div>
        <div className="form-grid">
          <label className="form-field">
            <span>Kho</span>
            <select value={warehouseId} onChange={(event) => updateFilter(setWarehouseId, event.target.value)}>
              <option value="">Tất cả kho</option>
              {warehouses.map((item) => <option key={item.warehouseId} value={item.warehouseId}>{item.warehouseCode} — {item.warehouseName}</option>)}
            </select>
          </label>
          <label className="form-field">
            <span>Sản phẩm</span>
            <select value={productId} onChange={(event) => updateFilter(setProductId, event.target.value)}>
              <option value="">Tất cả sản phẩm</option>
              {products.map((item) => <option key={item.productId} value={item.productId}>{item.sku} — {item.productName}</option>)}
            </select>
          </label>
          {['overview', 'receipts', 'shipments', 'movements', 'stock-counts'].includes(report) ? (
            <>
              <label className="form-field">
                <span>Từ ngày</span>
                <input type="date" value={fromDate} onChange={(event) => updateFilter(setFromDate, event.target.value)} />
              </label>
              <label className="form-field">
                <span>Đến ngày</span>
                <input type="date" value={toDate} onChange={(event) => updateFilter(setToDate, event.target.value)} />
              </label>
            </>
          ) : null}
          {['receipts', 'shipments', 'stock-counts'].includes(report) ? (
            <label className="form-field">
              <span>Trạng thái đã ghi nhận</span>
              <select value={status} onChange={(event) => updateFilter(setStatus, event.target.value)}>
                <option value="">Tất cả trạng thái hợp lệ</option>
                {(report === 'receipts'
                  ? ['Accepted', 'PartiallyAccepted']
                  : report === 'shipments'
                    ? ['Shipped', 'Delivered']
                    : ['Completed']).map((item) => <option key={item} value={item}>{item}</option>)}
              </select>
            </label>
          ) : null}
            {report === 'receipts' ? (
              <label className="form-field">
                <span>Nhà cung cấp</span>
                <select value={supplierId} onChange={(event) => updateFilter(setSupplierId, event.target.value)}>
                  <option value="">Tất cả nhà cung cấp</option>
                  {suppliers.map((item) => <option key={item.supplierId} value={item.supplierId}>{item.supplierCode} — {item.supplierName}</option>)}
                </select>
              </label>
            ) : null}
            {report === 'shipments' ? (
              <label className="form-field">
                <span>Khách hàng</span>
                <select value={customerId} onChange={(event) => updateFilter(setCustomerId, event.target.value)}>
                  <option value="">Tất cả khách hàng</option>
                  {customers.map((item) => <option key={item.customerId} value={item.customerId}>{item.customerCode} — {item.customerName}</option>)}
                </select>
              </label>
            ) : null}
          {['stock-alerts', 'expiry-alerts'].includes(report) ? (
            <label className="form-field">
              <span>Cơ sở so sánh tồn</span>
              <select value={quantityBasis} onChange={(event) => updateFilter(setQuantityBasis, event.target.value as 'OnHand' | 'Available')}>
                <option value="Available">Khả dụng (OnHand − Reserved)</option>
                <option value="OnHand">Tồn thực tế (OnHand)</option>
              </select>
            </label>
          ) : null}
          {report === 'expiry-alerts' ? (
            <label className="form-field">
              <span>Cảnh báo trước hạn (ngày)</span>
              <input min="0" max="3650" type="number" value={expiryWithinDays} onChange={(event) => updateFilter(setExpiryWithinDays, event.target.value)} />
            </label>
          ) : null}
          {report === 'slow-moving' ? (
            <label className="form-field">
              <span>Không biến động tối thiểu (ngày)</span>
              <input min="1" max="3650" type="number" value={inactiveDays} onChange={(event) => updateFilter(setInactiveDays, event.target.value)} />
            </label>
          ) : null}
        </div>
        {productsQuery.error ? <ErrorBanner message={`Không tải được sản phẩm: ${productsQuery.error}`} onRetry={productsQuery.reload} /> : null}
        {warehousesQuery.error ? <ErrorBanner message={`Không tải được kho: ${warehousesQuery.error}`} onRetry={warehousesQuery.reload} /> : null}
        {report === 'receipts' && suppliersQuery.error ? <ErrorBanner message={`Không tải được nhà cung cấp: ${suppliersQuery.error}`} onRetry={suppliersQuery.reload} /> : null}
        {report === 'shipments' && customersQuery.error ? <ErrorBanner message={`Không tải được khách hàng: ${customersQuery.error}`} onRetry={customersQuery.reload} /> : null}
      </section>

      {error ? <ErrorBanner message={error} onRetry={() => setReloadVersion((current) => current + 1)} /> : null}

      {result ? (
        <section className="panel report-result-panel">
          <div className="report-result-heading">
            <div>
              <span className="report-section-eyebrow">RESULTS</span>
              <h2>{reportOptions.find((option) => option.key === report)?.label ?? 'Báo cáo kho'}</h2>
              <p>{info?.totalCount ?? 0} dòng phù hợp với điều kiện truy vấn</p>
            </div>
            <PermissionButton
              className="btn btn-secondary"
              disabled={table.rows.length === 0}
              onClick={() => exportCsv(table.headings, table.rows, report)}
              permissionCode="reports.export"
              type="button"
            >
              Xuất CSV trang hiện tại
            </PermissionButton>
          </div>
          {result.kind === 'overview' ? (
            <>
              <div className="report-overview-kpis">
                <div data-tone="blue">
                  <span>Phiếu nhập đã ghi nhận</span>
                  <strong>{formatQuantity(result.overview.postedReceiptCount)}</strong>
                </div>
                <div data-tone="green">
                  <span>Phiếu giao đã xuất</span>
                  <strong>{formatQuantity(result.overview.shippedDeliveryCount)}</strong>
                </div>
                <div data-tone="violet">
                  <span>Dòng tồn kho</span>
                  <strong>{formatQuantity(result.overview.inventoryBalanceCount)}</strong>
                </div>
              </div>
              {result.overview.stockByProduct.length > 0 ? (
                <div className="report-overview-visuals">
                  <section className="report-stock-chart" aria-label="Tồn thực tế theo sản phẩm">
                    <div className="report-chart-heading">
                      <div>
                        <span>BIỂU ĐỒ TỒN THỰC TẾ</span>
                        <strong>Phân bổ theo sản phẩm</strong>
                      </div>
                      <span>{result.overview.stockByProduct.length} sản phẩm</span>
                    </div>
                    <div className="report-stock-bars">
                      {result.overview.stockByProduct.slice(0, 8).map((item) => {
                        const max = Math.max(...result.overview.stockByProduct.slice(0, 8).map((stock) => stock.quantityOnHand), 1)
                        const width = Math.max(4, (item.quantityOnHand / max) * 100)
                        return (
                          <div className="report-stock-bar" key={item.productId} title={`${item.productName}: ${formatQuantity(item.quantityOnHand)} ${item.baseUnitCode ?? ''}`}>
                            <div>
                              <strong>{item.sku}</strong>
                              <span>{item.productName}</span>
                            </div>
                            <div className="report-stock-bar-track">
                              <span style={{ width: `${width}%` }} />
                            </div>
                            <b>{formatQuantity(item.quantityOnHand)}</b>
                          </div>
                        )
                      })}
                    </div>
                  </section>
                  {result.overview.transactions.length > 0 ? (
                    <section className="report-transaction-chart" aria-label="Loại giao dịch tồn kho">
                      <div className="report-chart-heading">
                        <div>
                          <span>GIAO DỊCH</span>
                          <strong>Số chứng từ theo loại</strong>
                        </div>
                      </div>
                      <div className="report-transaction-list">
                        {result.overview.transactions.map((item) => (
                          <div key={item.transactionType}>
                            <span>{item.transactionType}</span>
                            <strong>{formatQuantity(item.count)}</strong>
                          </div>
                        ))}
                      </div>
                    </section>
                  ) : null}
                </div>
              ) : (
                <div className="report-overview-empty">Chưa có dữ liệu tồn kho để hiển thị biểu đồ.</div>
              )}
            </>
          ) : summary.length > 0 ? (
            <div className="report-summary">
              {summary.map((item, index) => (
                <div className={`report-summary-card report-summary-card-${index % 4}`} key={item}>
                  <span className="report-summary-mark"><Icon name={report === 'overview' ? 'overview' : report === 'receipts' ? 'receiving' : report === 'shipments' ? 'outbound' : 'inventory'} size={16} /></span>
                  <span>{item}</span>
                </div>
              ))}
            </div>
          ) : null}
          <DataTable
            columns={columns}
            emptyMessage={loading ? 'Đang tải dữ liệu báo cáo…' : 'Không có dữ liệu phù hợp với bộ lọc.'}
            getKey={(row) => row.key}
            loading={loading}
            rows={table.rows}
          />
          {info && info.totalCount > 0 ? (
            <div className="table-pagination">
              <span>Trang {info.page} / {pageCount} · CSV chỉ xuất trang đang xem</span>
              <div>
                <button className="btn btn-secondary" disabled={page <= 1 || loading} onClick={() => setPage((current) => current - 1)} type="button">Trước</button>
                <button className="btn btn-secondary" disabled={page >= pageCount || loading} onClick={() => setPage((current) => current + 1)} type="button">Tiếp</button>
              </div>
            </div>
          ) : null}
        </section>
      ) : loading ? (
        <section className="panel report-loading-panel"><div className="table-message"><span className="spinner" aria-hidden="true" /> Đang tải báo cáo…</div></section>
      ) : null}
    </div>
  )
}

export default ReportsPage
