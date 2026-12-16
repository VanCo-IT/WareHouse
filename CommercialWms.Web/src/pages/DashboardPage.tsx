import { Link } from 'react-router-dom'
import { ErrorBanner, Icon } from '../components/Ui'
import type { IconName } from '../components/Ui'
import { useApiQuery } from '../hooks/useApiQuery'
import { apiRoutes } from '../services/catalogApi'
import { inventoryRoutes } from '../services/inventoryApi'
import { receivingRoutes } from '../services/receivingApi'
import { outboundRoutes } from '../services/outboundApi'
import { warehouseRoutes } from '../services/warehouseApi'
import type {
  BrandResponse,
  CategoryResponse,
  InventoryStockPageResponse,
  InventoryTransactionPageResponse,
  ProductResponse,
  SupplierResponse,
  WarehouseResponse,
} from '../types/contracts'
import type { OutboundOrderListItemResponse, OutboundPageResponse } from '../types/contracts'

const recentTransactionsPath = `${inventoryRoutes.transactions}?page=1&pageSize=6`

function displayCount(loading: boolean, error: string | null, count: number | undefined) {
  if (loading) return '…'
  if (error || count === undefined) return '—'
  return count.toLocaleString('vi-VN')
}

function formatQuantity(value: number) {
  return `${value > 0 ? '+' : ''}${value.toLocaleString('vi-VN', { maximumFractionDigits: 3 })}`
}

function formatDateTime(value: string) {
  const date = new Date(value)
  return Number.isNaN(date.getTime())
    ? value
    : date.toLocaleString('vi-VN', {
        day: '2-digit',
        month: 'short',
        hour: '2-digit',
        minute: '2-digit',
      })
}

function transactionLabel(transactionType: string) {
  const labels: Record<string, string> = {
    Receipt: 'Nhập kho',
    Issue: 'Xuất kho',
    Adjustment: 'Điều chỉnh tồn',
    TransferIn: 'Điều chuyển đến',
    TransferOut: 'Điều chuyển đi',
  }
  return labels[transactionType] ?? transactionType
}

function warehouseTypeLabel(warehouseType: WarehouseResponse['warehouseType']) {
  if (warehouseType === 'Central') return 'Kho trung tâm'
  if (warehouseType === 'Branch') return 'Kho chi nhánh'
  return 'Chưa phân loại'
}

function DashboardPage() {
  const products = useApiQuery<ProductResponse[]>(apiRoutes.products)
  const categories = useApiQuery<CategoryResponse[]>(apiRoutes.categories)
  const brands = useApiQuery<BrandResponse[]>(apiRoutes.brands)
  const suppliers = useApiQuery<SupplierResponse[]>(apiRoutes.suppliers)
  const stock = useApiQuery<InventoryStockPageResponse>(inventoryRoutes.stock)
  const receipts = useApiQuery<unknown[]>(receivingRoutes.receipts)
  const orders = useApiQuery<OutboundPageResponse<OutboundOrderListItemResponse>>(outboundRoutes.orders)
  const warehouses = useApiQuery<WarehouseResponse[]>(warehouseRoutes.warehouses)
  const recentActivity = useApiQuery<InventoryTransactionPageResponse>(recentTransactionsPath)
  const queries = [
    products,
    categories,
    brands,
    suppliers,
    stock,
    receipts,
    orders,
    warehouses,
    recentActivity,
  ]
  const firstError = queries.find((query) => query.error)
  const isLoading = queries.some((query) => query.loading)
  const activeWarehouseCount = warehouses.data?.filter((warehouse) => warehouse.isActive).length
  const stockRows = stock.data?.totalCount
  const receiptCount = receipts.data?.length
  const orderCount = orders.data?.totalCount
  const chartMetrics = [
    { label: 'Phiếu nhập', count: receiptCount ?? null, color: '#347bc5' },
    { label: 'Đơn xuất', count: orderCount ?? null, color: '#229985' },
  ]
  const chartMax = Math.max(...chartMetrics.map((metric) => metric.count ?? 0), 0)
  const chartTickValues = chartMax <= 4
    ? Array.from({ length: chartMax + 1 }, (_, index) => index)
    : [...new Set([0, 0.25, 0.5, 0.75, 1].map((ratio) => Math.round(chartMax * ratio)))]
  const warehouseList = warehouses.data ?? []

  const kpis: Array<{
    title: string
    detail: string
    path: string
    icon: IconName
    tone: string
    value: string
  }> = [
    {
      title: 'Sản phẩm',
      detail: 'Danh mục hàng hóa',
      path: '/products',
      icon: 'product',
      tone: 'blue',
      value: displayCount(products.loading, products.error, products.data?.length),
    },
    {
      title: 'Kho trong phạm vi',
      detail: 'Theo phân quyền hiện tại',
      path: '/warehouses',
      icon: 'warehouse',
      tone: 'teal',
      value: displayCount(warehouses.loading, warehouses.error, warehouseList.length || 0),
    },
    {
      title: 'Phiếu nhập',
      detail: 'Chứng từ nhận hàng',
      path: '/receiving',
      icon: 'receiving',
      tone: 'amber',
      value: displayCount(receipts.loading, receipts.error, receiptCount),
    },
    {
      title: 'Đơn xuất',
      detail: 'Tổng số đơn theo API',
      path: '/outbound',
      icon: 'outbound',
      tone: 'violet',
      value: displayCount(orders.loading, orders.error, orderCount),
    },
    {
      title: 'Dòng số dư tồn',
      detail: 'Theo lot và vị trí',
      path: '/inventory',
      icon: 'inventory',
      tone: 'sky',
      value: displayCount(stock.loading, stock.error, stockRows),
    },
    {
      title: 'Danh mục',
      detail: 'Phân loại sản phẩm',
      path: '/categories',
      icon: 'category',
      tone: 'rose',
      value: displayCount(categories.loading, categories.error, categories.data?.length),
    },
    {
      title: 'Thương hiệu',
      detail: 'Thương hiệu đã khai báo',
      path: '/brands',
      icon: 'brand',
      tone: 'indigo',
      value: displayCount(brands.loading, brands.error, brands.data?.length),
    },
    {
      title: 'Nhà cung cấp',
      detail: 'Đối tác cung ứng',
      path: '/suppliers',
      icon: 'supplier',
      tone: 'green',
      value: displayCount(suppliers.loading, suppliers.error, suppliers.data?.length),
    },
  ]

  return (
    <div className="dashboard-page">
      <header className="dashboard-hero">
        <div className="dashboard-hero-copy">
          <span className="dashboard-hero-eyebrow">COMMERCIAL WMS · OVERVIEW</span>
          <h1>Tổng quan vận hành</h1>
          <p>Theo dõi danh mục, luồng chứng từ và tình trạng kho trong phạm vi được cấp quyền.</p>
        </div>
        <div className={`dashboard-sync-state${firstError ? ' has-error' : ''}`} role="status">
          <span className="dashboard-sync-dot" />
          <span>
            <strong>{isLoading ? 'Đang đồng bộ' : firstError ? 'Cần kiểm tra kết nối' : 'Dữ liệu đã đồng bộ'}</strong>
            <small>{firstError ? 'Một số nguồn API chưa phản hồi' : 'Số liệu lấy trực tiếp từ API'}</small>
          </span>
        </div>
      </header>

      {firstError?.error ? (
        <ErrorBanner
          message={firstError.error}
          onRetry={() => queries.forEach((query) => query.reload())}
        />
      ) : null}

      <section aria-label="Chỉ số tổng quan" className="dashboard-kpi-grid">
        {kpis.map((kpi) => (
          <Link className={`dashboard-kpi dashboard-kpi-${kpi.tone}`} key={kpi.path} to={kpi.path}>
            <span className="dashboard-kpi-icon"><Icon name={kpi.icon} size={21} /></span>
            <span className="dashboard-kpi-copy">
              <span className="dashboard-kpi-label">{kpi.title}</span>
              <strong className="dashboard-kpi-value">{kpi.value}</strong>
              <span className="dashboard-kpi-detail">{kpi.detail}</span>
            </span>
            <span aria-hidden="true" className="dashboard-kpi-arrow">↗</span>
          </Link>
        ))}
      </section>

      <div className="dashboard-primary-grid">
        <section aria-labelledby="dashboard-chart-title" className="dashboard-panel dashboard-chart-card">
          <div className="dashboard-panel-heading">
            <div>
              <span className="dashboard-section-eyebrow">DOCUMENTS</span>
              <h2 id="dashboard-chart-title">Chứng từ theo nghiệp vụ</h2>
              <p>Số phiếu nhập và đơn xuất hiện có theo dữ liệu API.</p>
            </div>
            <Link className="dashboard-panel-link" to="/reports">Báo cáo <span aria-hidden="true">→</span></Link>
          </div>
          <div className="dashboard-chart-legend">
            {chartMetrics.map((metric) => (
              <span key={metric.label}>
                <i style={{ backgroundColor: metric.color }} />
                {metric.label}
              </span>
            ))}
          </div>
          {receipts.loading || orders.loading ? (
            <div className="dashboard-chart-empty">Đang tải dữ liệu chứng từ…</div>
          ) : receipts.error || orders.error ? (
            <div className="dashboard-chart-empty">Không thể hiển thị biểu đồ khi nguồn chứng từ chưa tải được.</div>
          ) : chartMetrics.some((metric) => metric.count === null) ? (
            <div className="dashboard-chart-empty">Chưa có dữ liệu chứng từ để hiển thị.</div>
          ) : chartMax === 0 ? (
            <div className="dashboard-chart-empty">Chưa có chứng từ nhập hoặc xuất.</div>
          ) : (
            <div className="dashboard-chart-wrap">
              <svg
                aria-label="Biểu đồ so sánh số phiếu nhập và đơn xuất"
                className="dashboard-document-chart"
                role="img"
                viewBox="0 0 560 220"
              >
                <title>So sánh số chứng từ nhập và xuất</title>
                {chartTickValues.map((value) => {
                  const ratio = chartMax === 0 ? 0 : value / chartMax
                  const y = 172 - ratio * 134
                  return (
                    <g key={ratio}>
                      <line className="dashboard-chart-gridline" x1="58" x2="538" y1={y} y2={y} />
                      <text className="dashboard-chart-axis-label" textAnchor="end" x="48" y={y + 4}>
                        {value.toLocaleString('vi-VN')}
                      </text>
                    </g>
                  )
                })}
                {chartMetrics.map((metric, index) => {
                  const center = index === 0 ? 190 : 405
                  const barHeight = ((metric.count ?? 0) / chartMax) * 134
                  return (
                    <g key={metric.label}>
                      <rect
                        fill={metric.color}
                        height={barHeight}
                        rx="9"
                        width="76"
                        x={center - 38}
                        y={172 - barHeight}
                      >
                        <title>{`${metric.label}: ${metric.count?.toLocaleString('vi-VN') ?? '—'}`}</title>
                      </rect>
                      <text className="dashboard-chart-value" textAnchor="middle" x={center} y={Math.max(162 - barHeight, 27)}>
                        {metric.count?.toLocaleString('vi-VN') ?? '—'}
                      </text>
                      <text className="dashboard-chart-category" textAnchor="middle" x={center} y="205">
                        {metric.label}
                      </text>
                    </g>
                  )
                })}
              </svg>
            </div>
          )}
          <div className="dashboard-chart-footnote">
            <span className="dashboard-chart-info">i</span>
            Số liệu là tổng chứng từ được API trả về; đây không phải biểu đồ xu hướng theo thời gian.
          </div>
        </section>

        <section aria-labelledby="dashboard-warehouse-title" className="dashboard-panel dashboard-warehouse-card">
          <div className="dashboard-panel-heading">
            <div>
              <span className="dashboard-section-eyebrow">WAREHOUSE NETWORK</span>
              <h2 id="dashboard-warehouse-title">Thống kê kho</h2>
              <p>Chỉ bao gồm các kho trong phạm vi tài khoản.</p>
            </div>
            <Link aria-label="Mở quản lý kho" className="dashboard-icon-link" to="/warehouses">
              <Icon name="warehouse" size={18} />
            </Link>
          </div>
          <div className="dashboard-warehouse-stats">
            <div>
              <span>Trong phạm vi</span>
              <strong>{displayCount(warehouses.loading, warehouses.error, warehouseList.length || 0)}</strong>
            </div>
            <div>
              <span>Đang hoạt động</span>
              <strong>{displayCount(warehouses.loading, warehouses.error, activeWarehouseCount)}</strong>
            </div>
            <div>
              <span>Trung tâm</span>
              <strong>{displayCount(
                warehouses.loading,
                warehouses.error,
                warehouseList.filter((warehouse) => warehouse.warehouseType === 'Central').length,
              )}</strong>
            </div>
            <div>
              <span>Chi nhánh</span>
              <strong>{displayCount(
                warehouses.loading,
                warehouses.error,
                warehouseList.filter((warehouse) => warehouse.warehouseType === 'Branch').length,
              )}</strong>
            </div>
          </div>
          {warehouses.loading ? (
            <div className="dashboard-list-empty">Đang tải danh sách kho…</div>
          ) : warehouses.error ? (
            <div className="dashboard-list-empty">Không tải được danh sách kho.</div>
          ) : warehouseList.length === 0 ? (
            <div className="dashboard-list-empty">Không có kho trong phạm vi được cấp.</div>
          ) : (
            <div className="dashboard-warehouse-list">
              {warehouseList.slice(0, 4).map((warehouse) => (
                <div className="dashboard-warehouse-row" key={warehouse.warehouseId}>
                  <span className="dashboard-warehouse-mark"><Icon name="warehouse" size={17} /></span>
                  <span className="dashboard-warehouse-name">
                    <strong>{warehouse.warehouseName}</strong>
                    <small>{warehouse.warehouseCode} · {warehouseTypeLabel(warehouse.warehouseType)}</small>
                  </span>
                  <span className={`dashboard-warehouse-status${warehouse.isActive ? ' is-active' : ''}`}>
                    {warehouse.isActive ? 'Hoạt động' : 'Tạm dừng'}
                  </span>
                </div>
              ))}
            </div>
          )}
          <Link className="dashboard-warehouse-footer" to="/warehouses">
            Xem quản lý kho <span aria-hidden="true">→</span>
          </Link>
        </section>
      </div>

      <section aria-labelledby="dashboard-recent-title" className="dashboard-panel dashboard-recent-card">
        <div className="dashboard-panel-heading">
          <div>
            <span className="dashboard-section-eyebrow">LIVE INVENTORY LEDGER</span>
            <h2 id="dashboard-recent-title">Hoạt động tồn kho gần đây</h2>
            <p>Giao dịch mới nhất trong phạm vi kho được phép truy cập.</p>
          </div>
          <Link className="dashboard-panel-link" to="/inventory">Mở sổ tồn <span aria-hidden="true">→</span></Link>
        </div>
        {recentActivity.loading ? (
          <div className="dashboard-list-empty">Đang tải giao dịch gần đây…</div>
        ) : recentActivity.error ? (
          <div className="dashboard-list-empty">Không tải được lịch sử giao dịch.</div>
        ) : recentActivity.data?.items.length === 0 ? (
          <div className="dashboard-list-empty">Chưa có phát sinh tồn kho.</div>
        ) : (
          <div className="dashboard-activity-list">
            {recentActivity.data?.items.map((transaction) => {
              const isIncrease = transaction.quantityChange > 0
              return (
                <article className="dashboard-activity-row" key={transaction.transactionId}>
                  <span className={`dashboard-activity-icon${isIncrease ? ' is-increase' : ' is-decrease'}`}>
                    <Icon name={isIncrease ? 'receiving' : 'outbound'} size={18} />
                  </span>
                  <span className="dashboard-activity-main">
                    <strong>{transactionLabel(transaction.transactionType)}</strong>
                    <small>{transaction.productName} · {transaction.sku} · Lô {transaction.lotCode}</small>
                    <span className="dashboard-activity-meta">
                      <Icon name="warehouse" size={13} />
                      {transaction.warehouseName}
                      <span className="dashboard-activity-separator">·</span>
                      <Icon name="clock" size={13} />
                      <time dateTime={transaction.occurredAt}>{formatDateTime(transaction.occurredAt)}</time>
                    </span>
                  </span>
                  <span className={`dashboard-activity-quantity${isIncrease ? ' is-increase' : ' is-decrease'}`}>
                    <strong>{formatQuantity(transaction.quantityChange)}</strong>
                    <small>đơn vị cơ sở</small>
                  </span>
                </article>
              )
            })}
          </div>
        )}
      </section>
    </div>
  )
}

export default DashboardPage
