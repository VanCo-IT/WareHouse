import { Link } from 'react-router-dom'
import { ErrorBanner, PageHeading } from '../components/Ui'
import { useApiQuery } from '../hooks/useApiQuery'
import { apiRoutes } from '../services/catalogApi'
import { inventoryRoutes } from '../services/inventoryApi'
import { receivingRoutes } from '../services/receivingApi'
import { outboundRoutes } from '../services/outboundApi'
import type { InventoryStockPageResponse } from '../types/contracts'
import type { OutboundPageResponse, OutboundOrderListItemResponse } from '../types/contracts'
import type {
  BrandResponse,
  CategoryResponse,
  ProductResponse,
  SupplierResponse,
} from '../types/contracts'

const cards = [
  { title: 'Sản phẩm', path: '/products', symbol: 'SP' },
  { title: 'Danh mục', path: '/categories', symbol: 'DM' },
  { title: 'Thương hiệu', path: '/brands', symbol: 'TH' },
  { title: 'Nhà cung cấp', path: '/suppliers', symbol: 'NCC' },
]

function DashboardPage() {
  const products = useApiQuery<ProductResponse[]>(apiRoutes.products)
  const categories = useApiQuery<CategoryResponse[]>(apiRoutes.categories)
  const brands = useApiQuery<BrandResponse[]>(apiRoutes.brands)
  const suppliers = useApiQuery<SupplierResponse[]>(apiRoutes.suppliers)
  const stock = useApiQuery<InventoryStockPageResponse>(inventoryRoutes.stock)
  const receipts = useApiQuery<unknown[]>(receivingRoutes.receipts)
  const orders = useApiQuery<OutboundPageResponse<OutboundOrderListItemResponse>>(outboundRoutes.orders)
  const queries = [products, categories, brands, suppliers, stock, receipts, orders]
  const firstError = queries.find((query) => query.error)

  const counts = [
    products.data?.length,
    categories.data?.length,
    brands.data?.length,
    suppliers.data?.length,
  ]

  return (
    <>
      <PageHeading
        description="Tổng quan số liệu danh mục được lấy trực tiếp từ CommercialWms.Api."
        eyebrow="Không gian làm việc"
        title="Tổng quan"
      />

      {firstError?.error ? (
        <ErrorBanner message={firstError.error} onRetry={() => queries.forEach((query) => query.reload())} />
      ) : null}

      <div className="dashboard-grid">
        {cards.map((card, index) => {
          const query = queries[index]
          const count = counts[index]
          return (
            <Link className="metric-card panel" key={card.path} to={card.path}>
              <span className="metric-symbol">{card.symbol}</span>
              <span className="metric-copy">
                <span className="metric-label">{card.title}</span>
                <strong className="metric-value">
                  {query.loading ? '…' : query.error ? '—' : count ?? 0}
                </strong>
                <span className="metric-footnote">
                  {query.error ? 'Không tải được dữ liệu' : 'Bản ghi thực tế'}
                </span>
              </span>
              <span aria-hidden="true" className="metric-arrow">
                ↗
              </span>
            </Link>
          )
        })}
      </div>

      <section className="panel dashboard-operations">
        <div>
          <div className="eyebrow">Hoạt động kho</div>
          <h2>Dữ liệu vận hành hiện tại</h2>
        </div>
        <div className="dashboard-grid dashboard-grid-operations">
          <Link className="metric-card panel" to="/inventory">
            <span className="metric-symbol">TK</span>
            <span className="metric-copy">
              <span className="metric-label">Tồn khả dụng</span>
              <strong className="metric-value">{stock.loading ? '…' : stock.error ? '—' : stock.data?.totalAvailable.toLocaleString('vi-VN') ?? '0'}</strong>
              <span className="metric-footnote">Lấy trực tiếp từ số dư kho</span>
            </span>
          </Link>
          <Link className="metric-card panel" to="/receiving">
            <span className="metric-symbol">NH</span>
            <span className="metric-copy">
              <span className="metric-label">Phiếu nhập</span>
              <strong className="metric-value">{receipts.loading ? '…' : receipts.error ? '—' : receipts.data?.length ?? 0}</strong>
              <span className="metric-footnote">Chứng từ nhập kho</span>
            </span>
          </Link>
          <Link className="metric-card panel" to="/outbound">
            <span className="metric-symbol">XH</span>
            <span className="metric-copy">
              <span className="metric-label">Đơn xuất</span>
              <strong className="metric-value">{orders.loading ? '…' : orders.error ? '—' : orders.data?.totalCount ?? 0}</strong>
              <span className="metric-footnote">Đơn bán hiện có</span>
            </span>
          </Link>
        </div>
      </section>

      <section className="panel dashboard-note">
        <div>
          <div className="eyebrow">Trạng thái tích hợp</div>
          <h2>Hệ thống đang kết nối API thật</h2>
          <p>
            Số liệu danh mục và vận hành được lấy trực tiếp từ Commercial WMS; trạng thái “—” có nghĩa
            dữ liệu API tương ứng đang không tải được.
          </p>
        </div>
        <span className="live-indicator">
          <span className={firstError ? 'offline' : ''} />
          {firstError ? 'Một số API lỗi' : 'API trực tiếp'}
        </span>
      </section>
    </>
  )
}

export default DashboardPage
