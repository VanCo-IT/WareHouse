import { useEffect, useMemo, useState } from 'react'
import type { FormEvent, KeyboardEvent } from 'react'
import {
  DataTable,
  ErrorBanner,
  Modal,
  NoticeBanner,
  StatusBadge,
  ValidationSummary,
} from '../components/Ui'
import { PermissionButton } from '../components/PermissionButton'
import { useApiQuery } from '../hooks/useApiQuery'
import { ApiError, getErrorMessage } from '../services/apiClient'
import { apiRoutes, catalogApi } from '../services/catalogApi'
import type {
  BrandResponse,
  CategoryResponse,
  InventoryStockPageResponse,
  InventoryTransactionPageResponse,
  ProductCreateRequest,
  ProductDetailResponse,
  ProductInventorySummaryResponse,
  ProductResponse,
  ProductUpdateRequest,
  UnitResponse,
} from '../types/contracts'
import { inventoryApi, inventoryRoutes } from '../services/inventoryApi'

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
const recentInventoryTransactionsPath = `${inventoryRoutes.transactions}?page=1&pageSize=20`
const CATEGORY_CHART_COLORS = ['#286da9', '#a65c00', '#197765', '#6f5da5', '#b74f4c', '#38788f', '#76553e', '#567339']

type CategoryChartItem = {
  categoryId: number
  categoryName: string
  count: number
  color: string
}

type TreemapRect = CategoryChartItem & {
  x: number
  y: number
  width: number
  height: number
}

function formatDetailDate(value: string | null) {
  if (!value) return '—'
  const date = new Date(`${value.slice(0, 10)}T00:00:00`)
  return Number.isNaN(date.getTime()) ? value : date.toLocaleDateString('vi-VN')
}

function formatQuantity(value: number | null) {
  return value === null ? '—' : value.toLocaleString('vi-VN', { maximumFractionDigits: 6 })
}

function layoutTreemap(items: CategoryChartItem[], x = 0, y = 0, width = 1000, height = 560): TreemapRect[] {
  if (items.length === 0) return []
  if (items.length === 1) return [{ ...items[0], x, y, width, height }]

  const total = items.reduce((sum, item) => sum + item.count, 0)
  let splitIndex = 1
  let cumulativeCount = items[0].count
  let leftCount = cumulativeCount
  let closestDifference = Math.abs(total - leftCount * 2)

  for (let index = 2; index < items.length; index += 1) {
    cumulativeCount += items[index - 1].count
    const candidateCount = cumulativeCount
    const difference = Math.abs(total - candidateCount * 2)
    if (difference < closestDifference) {
      splitIndex = index
      leftCount = candidateCount
      closestDifference = difference
    }
  }

  const leftItems = items.slice(0, splitIndex)
  const rightItems = items.slice(splitIndex)
  const leftWeight = leftItems.reduce((sum, item) => sum + item.count, 0)
  const ratio = leftWeight / total

  if (width >= height) {
    const leftWidth = width * ratio
    return [
      ...layoutTreemap(leftItems, x, y, leftWidth, height),
      ...layoutTreemap(rightItems, x + leftWidth, y, width - leftWidth, height),
    ]
  }

  const topHeight = height * ratio
  return [
    ...layoutTreemap(leftItems, x, y, width, topHeight),
    ...layoutTreemap(rightItems, x, y + topHeight, width, height - topHeight),
  ]
}

function ProductCategoryCharts({
  categories,
  loading,
  error,
  total,
}: {
  categories: CategoryChartItem[]
  loading: boolean
  error: string | null
  total: number
}) {
  const [selectedCategoryId, setSelectedCategoryId] = useState<number | null>(null)
  const [hoveredCategoryId, setHoveredCategoryId] = useState<number | null>(null)
  const activeCategoryId = hoveredCategoryId ?? selectedCategoryId
  const activeCategory = categories.find((category) => category.categoryId === activeCategoryId) ?? null
  const treemap = useMemo(() => layoutTreemap(categories.filter((category) => category.count > 0)), [categories])
  const chartTotal = categories.reduce((sum, category) => sum + category.count, 0)
  const circumference = 2 * Math.PI * 56
  const donutSegments = useMemo(() => categories.map((category, index) => {
    const segmentLength = chartTotal > 0 ? category.count / chartTotal * circumference : 0
    const segmentOffset = categories.slice(0, index)
      .reduce((sum, previous) => sum + (chartTotal > 0 ? previous.count / chartTotal * circumference : 0), 0)
    return { category, segmentLength, segmentOffset }
  }), [categories, chartTotal, circumference])

  function toggleCategory(categoryId: number) {
    setSelectedCategoryId((current) => current === categoryId ? null : categoryId)
  }

  function handleCategoryKeyDown(event: KeyboardEvent<SVGCircleElement | SVGRectElement>, categoryId: number) {
    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault()
      toggleCategory(categoryId)
    }
  }

  return (
    <div aria-label="Biểu đồ cơ cấu danh mục" className="products-category-visuals">
      <section aria-label="Tỷ trọng sản phẩm theo danh mục" className="products-category-visual-card dashboard-panel">
        <div className="products-category-visual-heading">
          <div>
            <span className="dashboard-section-eyebrow">CATEGORY SHARE</span>
            <h3>Tỷ trọng danh mục</h3>
            <p>Di chuột hoặc chọn một phần để xem chi tiết.</p>
          </div>
        </div>
        {loading ? (
          <p className="products-chart-state" role="status">Đang tải cơ cấu danh mục…</p>
        ) : error ? (
          <p className="products-chart-state is-error" role="alert">Không thể tải dữ liệu để vẽ biểu đồ danh mục.</p>
        ) : total === 0 || chartTotal === 0 ? (
          <p className="products-chart-state" role="status">Chưa có sản phẩm để phân tích danh mục.</p>
        ) : categories.length === 0 ? (
          <p className="products-chart-state" role="status">API chưa trả về danh mục sản phẩm.</p>
        ) : (
          <>
            <div className="products-donut-layout">
              <svg aria-label={`Tỷ trọng ${chartTotal} sản phẩm theo danh mục`} className="products-donut-svg" role="img" viewBox="0 0 180 180">
                <circle className="products-donut-track" cx="90" cy="90" r="56" />
                {donutSegments.map(({ category, segmentLength, segmentOffset }) => {
                  const visibleLength = Math.max(0, segmentLength - 2)
                  const isActive = activeCategoryId === category.categoryId
                  const percent = category.count / chartTotal * 100
                  return (
                    <circle
                      aria-label={`${category.categoryName}: ${category.count} sản phẩm, ${percent.toFixed(1)}%`}
                      aria-pressed={selectedCategoryId === category.categoryId}
                      className={`products-donut-segment${isActive ? ' is-active' : ''}`}
                      cx="90"
                      cy="90"
                      fill="none"
                      key={category.categoryId}
                      onBlur={() => setHoveredCategoryId(null)}
                      onClick={() => toggleCategory(category.categoryId)}
                      onFocus={() => setHoveredCategoryId(category.categoryId)}
                      onKeyDown={(event) => handleCategoryKeyDown(event, category.categoryId)}
                      onMouseEnter={() => setHoveredCategoryId(category.categoryId)}
                      onMouseLeave={() => setHoveredCategoryId(null)}
                      r="56"
                      role="button"
                      stroke={category.color}
                      strokeDasharray={`${visibleLength} ${circumference - visibleLength}`}
                      strokeDashoffset={-segmentOffset}
                      strokeWidth={isActive ? 32 : 27}
                      tabIndex={0}
                      transform="rotate(-90 90 90)"
                    >
                      <title>{`${category.categoryName}: ${category.count} sản phẩm (${percent.toFixed(1)}%)`}</title>
                    </circle>
                  )
                })}
                <text className="products-donut-center-count" textAnchor="middle" x="90" y="87">
                  {activeCategory ? activeCategory.count.toLocaleString('vi-VN') : chartTotal.toLocaleString('vi-VN')}
                </text>
                <text className="products-donut-center-label" textAnchor="middle" x="90" y="105">
                  {activeCategory ? `${(activeCategory.count / chartTotal * 100).toFixed(1)}%` : 'SẢN PHẨM'}
                </text>
              </svg>
              <div aria-label="Chú thích danh mục" className="products-donut-legend">
                {categories.map((category) => (
                  <button
                    aria-pressed={selectedCategoryId === category.categoryId}
                    className={`products-donut-legend-item${activeCategoryId === category.categoryId ? ' is-active' : ''}`}
                    key={category.categoryId}
                    onBlur={() => setHoveredCategoryId(null)}
                    onClick={() => toggleCategory(category.categoryId)}
                    onFocus={() => setHoveredCategoryId(category.categoryId)}
                    onMouseEnter={() => setHoveredCategoryId(category.categoryId)}
                    onMouseLeave={() => setHoveredCategoryId(null)}
                    type="button"
                  >
                    <span aria-hidden="true" className="products-donut-swatch" style={{ backgroundColor: category.color }} />
                    <span className="products-donut-category-name" title={category.categoryName}>{category.categoryName}</span>
                    <strong>{category.count.toLocaleString('vi-VN')}</strong>
                    <small>{(category.count / chartTotal * 100).toFixed(1)}%</small>
                  </button>
                ))}
              </div>
            </div>
            <p aria-live="polite" className="products-category-active-detail">
              {activeCategory
                ? <><span aria-hidden="true" style={{ backgroundColor: activeCategory.color }} />{activeCategory.categoryName}: <strong>{activeCategory.count.toLocaleString('vi-VN')} sản phẩm</strong> · {(activeCategory.count / chartTotal * 100).toFixed(1)}%</>
                : 'Tổng số sản phẩm được phân bổ theo danh mục từ API.'}
            </p>
          </>
        )}
      </section>

      <section aria-label="Treemap danh mục sản phẩm" className="products-category-visual-card dashboard-panel">
        <div className="products-category-visual-heading">
          <div>
            <span className="dashboard-section-eyebrow">CATEGORY TREEMAP</span>
            <h3>Quy mô danh mục</h3>
            <p>Diện tích mỗi ô tỷ lệ với số sản phẩm thực tế.</p>
          </div>
        </div>
        {loading ? (
          <p className="products-chart-state" role="status">Đang tải cơ cấu danh mục…</p>
        ) : error ? (
          <p className="products-chart-state is-error" role="alert">Không thể tải dữ liệu để vẽ treemap.</p>
        ) : total === 0 || chartTotal === 0 ? (
          <p className="products-chart-state" role="status">Chưa có sản phẩm để phân tích danh mục.</p>
        ) : categories.length === 0 ? (
          <p className="products-chart-state" role="status">API chưa trả về danh mục sản phẩm.</p>
        ) : (
          <>
            <svg aria-label={`Treemap ${chartTotal} sản phẩm theo danh mục`} className="products-treemap-svg" role="group" viewBox="0 0 1000 560">
              {treemap.map((tile) => {
                const inset = 4
                const width = Math.max(0, tile.width - inset * 2)
                const height = Math.max(0, tile.height - inset * 2)
                const percent = tile.count / chartTotal * 100
                const isActive = activeCategoryId === tile.categoryId
                const hasRoomForName = width >= 170 && height >= 72
                return (
                  <g key={tile.categoryId}>
                    <rect
                      aria-label={`${tile.categoryName}: ${tile.count} sản phẩm, ${percent.toFixed(1)}%`}
                      aria-pressed={selectedCategoryId === tile.categoryId}
                      className={`products-treemap-tile${isActive ? ' is-active' : ''}`}
                      fill={tile.color}
                      height={height}
                      onBlur={() => setHoveredCategoryId(null)}
                      onClick={() => toggleCategory(tile.categoryId)}
                      onFocus={() => setHoveredCategoryId(tile.categoryId)}
                      onKeyDown={(event) => handleCategoryKeyDown(event, tile.categoryId)}
                      onMouseEnter={() => setHoveredCategoryId(tile.categoryId)}
                      onMouseLeave={() => setHoveredCategoryId(null)}
                      role="button"
                      tabIndex={0}
                      width={width}
                      x={tile.x + inset}
                      y={tile.y + inset}
                    >
                      <title>{`${tile.categoryName}: ${tile.count} sản phẩm (${percent.toFixed(1)}%)`}</title>
                    </rect>
                    {width >= 58 && height >= 38 ? (
                      <text
                        aria-hidden="true"
                        className="products-treemap-label"
                        pointerEvents="none"
                        x={tile.x + inset + Math.min(16, width * 0.08)}
                        y={tile.y + inset + height / 2}
                      >
                        {hasRoomForName ? (
                          <tspan className="products-treemap-name" x={tile.x + inset + Math.min(16, width * 0.08)} dy="-4">
                            {tile.categoryName.length > 23 ? `${tile.categoryName.slice(0, 21)}…` : tile.categoryName}
                          </tspan>
                        ) : null}
                        <tspan className="products-treemap-count" x={tile.x + inset + Math.min(16, width * 0.08)} dy={hasRoomForName ? '25' : '5'}>
                          {tile.count.toLocaleString('vi-VN')} sản phẩm · {percent.toFixed(1)}%
                        </tspan>
                      </text>
                    ) : null}
                  </g>
                )
              })}
            </svg>
            <p aria-live="polite" className="products-category-active-detail">
              {activeCategory
                ? <><span aria-hidden="true" style={{ backgroundColor: activeCategory.color }} />{activeCategory.categoryName}: <strong>{activeCategory.count.toLocaleString('vi-VN')} sản phẩm</strong> · {(activeCategory.count / chartTotal * 100).toFixed(1)}%</>
                : 'Di chuột, chạm hoặc chọn một ô để xem thông tin danh mục.'}
            </p>
          </>
        )}
      </section>
      <section aria-label="Biểu đồ cột số lượng sản phẩm theo danh mục" className="products-category-visual-card products-bar-chart-card dashboard-panel">
        <div className="products-category-visual-heading">
          <div>
            <span className="dashboard-section-eyebrow">CATEGORY PRODUCT COUNT</span>
            <h3>Số lượng sản phẩm theo danh mục</h3>
            <p>Trục dọc là số SKU và trục ngang là danh mục sản phẩm.</p>
          </div>
        </div>
        {loading ? (
          <p className="products-chart-state" role="status">Đang tải biểu đồ cột…</p>
        ) : error ? (
          <p className="products-chart-state is-error" role="alert">Không thể tải dữ liệu để vẽ biểu đồ cột.</p>
        ) : total === 0 || chartTotal === 0 ? (
          <p className="products-chart-state" role="status">Chưa có sản phẩm để phân tích danh mục.</p>
        ) : categories.length === 0 ? (
          <p className="products-chart-state" role="status">API chưa trả về danh mục sản phẩm.</p>
        ) : (
          <>
            {(() => {
              const chartWidth = 1000
              const chartHeight = 300
              const plotLeft = 54
              const plotRight = 970
              const plotTop = 24
              const plotBottom = 244
              const plotWidth = plotRight - plotLeft
              const plotHeight = plotBottom - plotTop
              const rawMax = Math.max(...categories.map((category) => category.count), 1)
              const axisMax = Math.max(1, Math.ceil(rawMax / 5) * 5)
              const ticks = [0, 1, 2, 3, 4, 5].map((step) => axisMax * step / 5)
              const slotWidth = plotWidth / categories.length
              const barWidth = Math.min(104, slotWidth * 0.58)
              return (
                <svg
                  aria-label={`Số lượng sản phẩm theo ${categories.length} danh mục`}
                  className="products-bar-chart-svg"
                  role="img"
                  viewBox={`0 0 ${chartWidth} ${chartHeight}`}
                >
                  {ticks.map((tick) => {
                    const y = plotBottom - tick / axisMax * plotHeight
                    return (
                      <g key={tick}>
                        <line className="products-bar-grid-line" x1={plotLeft} x2={plotRight} y1={y} y2={y} />
                        <text className="products-bar-axis-label" textAnchor="end" x={plotLeft - 12} y={y + 5}>
                          {Number.isInteger(tick) ? tick : tick.toFixed(1)}
                        </text>
                      </g>
                    )
                  })}
                  <text className="products-bar-axis-title" textAnchor="middle" transform={`translate(14 ${plotTop + plotHeight / 2}) rotate(-90)`}>
                    Số lượng sản phẩm
                  </text>
                  {categories.map((category, index) => {
                    const barHeight = category.count / axisMax * plotHeight
                    const x = plotLeft + slotWidth * index + (slotWidth - barWidth) / 2
                    const y = plotBottom - barHeight
                    const isActive = activeCategoryId === category.categoryId
                    const percent = category.count / chartTotal * 100
                    return (
                      <g key={category.categoryId}>
                        <rect
                          aria-label={`${category.categoryName}: ${category.count} sản phẩm, ${percent.toFixed(1)}%`}
                          aria-pressed={selectedCategoryId === category.categoryId}
                          className={`products-bar-column${isActive ? ' is-active' : ''}`}
                          fill={category.color}
                          height={barHeight}
                          onBlur={() => setHoveredCategoryId(null)}
                          onClick={() => toggleCategory(category.categoryId)}
                          onFocus={() => setHoveredCategoryId(category.categoryId)}
                          onKeyDown={(event) => handleCategoryKeyDown(event, category.categoryId)}
                          onMouseEnter={() => setHoveredCategoryId(category.categoryId)}
                          onMouseLeave={() => setHoveredCategoryId(null)}
                          role="button"
                          rx="5"
                          tabIndex={0}
                          width={barWidth}
                          x={x}
                          y={y}
                        >
                          <title>{`${category.categoryName}: ${category.count} sản phẩm (${percent.toFixed(1)}%)`}</title>
                        </rect>
                        <text
                          aria-hidden="true"
                          className="products-bar-value"
                          textAnchor="middle"
                          x={x + barWidth / 2}
                          y={Math.max(plotTop + 12, y - 9)}
                        >
                          {category.count}
                        </text>
                        <text
                          aria-hidden="true"
                          className="products-bar-category-label"
                          textAnchor="middle"
                          x={x + barWidth / 2}
                          y={plotBottom + 24}
                        >
                          {category.categoryName.length > 18
                            ? `${category.categoryName.slice(0, 16)}…`
                            : category.categoryName}
                        </text>
                      </g>
                    )
                  })}
                  <text className="products-bar-axis-title" textAnchor="middle" x={(plotLeft + plotRight) / 2} y={chartHeight - 12}>
                    Danh mục sản phẩm
                  </text>
                </svg>
              )
            })()}
            <p aria-live="polite" className="products-category-active-detail">
              {activeCategory
                ? <><span aria-hidden="true" style={{ backgroundColor: activeCategory.color }} />{activeCategory.categoryName}: <strong>{activeCategory.count.toLocaleString('vi-VN')} sản phẩm</strong> · {(activeCategory.count / chartTotal * 100).toFixed(1)}%</>
                : 'Di chuột, chạm hoặc chọn một cột để xem thông tin danh mục.'}
            </p>
          </>
        )}
      </section>
    </div>
  )
}

type ProductSplitTone = 'blue' | 'teal' | 'amber' | 'neutral'

function ProductSplitChart({
  title,
  caption,
  firstLabel,
  firstCount,
  firstTone,
  secondLabel,
  secondCount,
  secondTone,
  total,
  loading,
  error,
}: {
  title: string
  caption: string
  firstLabel: string
  firstCount: number
  firstTone: ProductSplitTone
  secondLabel: string
  secondCount: number
  secondTone: ProductSplitTone
  total: number
  loading: boolean
  error: string | null
}) {
  const firstPercent = total === 0 ? 0 : firstCount / total * 100
  const secondPercent = total === 0 ? 0 : secondCount / total * 100

  return (
    <section aria-label={title} className="dashboard-panel products-mini-chart">
      <div className="dashboard-panel-heading">
        <div>
          <span className="dashboard-section-eyebrow">PRODUCT MIX</span>
          <h2>{title}</h2>
          <p>{caption}</p>
        </div>
        {!loading && !error && total > 0
          ? <span className="products-chart-total">{total.toLocaleString('vi-VN')} SKU</span>
          : null}
      </div>
      {loading ? (
        <p className="products-chart-state" role="status">Đang tải dữ liệu sản phẩm…</p>
      ) : error ? (
        <p className="products-chart-state is-error" role="alert">Không thể tải dữ liệu sản phẩm.</p>
      ) : total === 0 ? (
        <p className="products-chart-state" role="status">Chưa có dữ liệu sản phẩm để phân tích.</p>
      ) : (
        <div className="products-mini-chart-content">
          <div
            aria-label={`${firstLabel}: ${firstCount}; ${secondLabel}: ${secondCount}`}
            className="products-split-bar"
            role="img"
          >
            <span className={`products-split-segment products-tone-${firstTone}`} style={{ width: `${firstPercent}%` }} />
            <span className={`products-split-segment products-tone-${secondTone}`} style={{ width: `${secondPercent}%` }} />
          </div>
          <div className="products-chart-legend">
            <div className="products-chart-legend-item">
              <span className={`products-chart-legend-dot products-tone-${firstTone}`} />
              <span>{firstLabel}</span>
              <strong>{firstCount.toLocaleString('vi-VN')}</strong>
              <small>{Math.round(firstPercent)}%</small>
            </div>
            <div className="products-chart-legend-item">
              <span className={`products-chart-legend-dot products-tone-${secondTone}`} />
              <span>{secondLabel}</span>
              <strong>{secondCount.toLocaleString('vi-VN')}</strong>
              <small>{Math.round(secondPercent)}%</small>
            </div>
          </div>
        </div>
      )}
    </section>
  )
}

function inventoryTransactionLabel(transactionType: string) {
  const labels: Record<string, string> = {
    Receipt: 'Nhập kho',
    Issue: 'Xuất kho',
    Adjustment: 'Điều chỉnh',
    TransferIn: 'Điều chuyển đến',
    TransferOut: 'Điều chuyển đi',
  }
  return labels[transactionType] ?? transactionType
}

function ProductMovementChart({
  transactions,
  totalCount,
  loading,
  error,
}: {
  transactions: InventoryTransactionPageResponse['items']
  totalCount: number
  loading: boolean
  error: string | null
}) {
  const counts = new Map<string, number>()
  transactions.forEach((transaction) => {
    counts.set(transaction.transactionType, (counts.get(transaction.transactionType) ?? 0) + 1)
  })
  const rows = [...counts.entries()]
    .map(([type, count]) => ({ type, label: inventoryTransactionLabel(type), count }))
    .sort((left, right) => right.count - left.count || left.label.localeCompare(right.label, 'vi'))
  const maxCount = Math.max(...rows.map((row) => row.count), 0)

  return (
    <section aria-label="Giao dịch tồn kho gần đây" className="products-analysis-side-card">
      <div className="products-analysis-side-heading">
        <div>
          <span className="dashboard-section-eyebrow">INVENTORY ACTIVITY</span>
          <h3>Giao dịch tồn kho</h3>
        </div>
        {!loading && !error
          ? <span>{totalCount.toLocaleString('vi-VN')}</span>
          : null}
      </div>
      <p className="products-analysis-side-caption">Phân loại trong 20 phát sinh gần nhất.</p>
      {loading ? (
        <p className="products-chart-state" role="status">Đang tải lịch sử tồn kho…</p>
      ) : error ? (
        <p className="products-chart-state is-error" role="alert">Không thể tải lịch sử tồn kho.</p>
      ) : totalCount === 0 ? (
        <p className="products-chart-state" role="status">Chưa có giao dịch tồn kho trong phạm vi tài khoản.</p>
      ) : rows.length === 0 ? (
        <p className="products-chart-state" role="status">Không có phát sinh trong trang dữ liệu gần nhất.</p>
      ) : (
        <div aria-label="Số giao dịch theo loại" className="products-movement-chart" role="img">
          {rows.map((row) => (
            <div className="products-movement-row" key={row.type}>
              <span>{row.label}</span>
              <span aria-hidden="true" className="products-movement-track">
                <span style={{ width: `${row.count / maxCount * 100}%` }} />
              </span>
              <strong>{row.count.toLocaleString('vi-VN')}</strong>
            </div>
          ))}
        </div>
      )}
    </section>
  )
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
      className="product-edit-modal"
      description="Tồn kho được chuẩn hóa theo đơn vị cơ sở; mỗi đơn vị đóng gói quy đổi trực tiếp về đơn vị này."
      onClose={onClose}
      title={product ? 'Cập nhật sản phẩm' : 'Thêm sản phẩm'}
      wide
    >
      <form className="form-stack product-edit-form" onSubmit={(event) => void submit(event)}>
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
        <section className="form-field-wide product-conversion-section">
          <div className="table-toolbar-copy product-conversion-heading">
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
          <PermissionButton className="btn btn-primary" disabled={saving || unitsLoading || Boolean(formError)} permissionCode={product ? 'products.update' : 'products.create'} type="submit">
            {saving ? 'Đang lưu…' : 'Lưu sản phẩm'}
          </PermissionButton>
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
  const stockQuery = useApiQuery<InventoryStockPageResponse>(inventoryRoutes.stock)
  const transactionsQuery = useApiQuery<InventoryTransactionPageResponse>(recentInventoryTransactionsPath)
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
  const catalogsLoading = query.loading || categoriesQuery.loading || brandsQuery.loading || unitsQuery.loading
  const catalogsHaveError = Boolean(query.error || categoriesQuery.error || brandsQuery.error || unitsQuery.error)
  const categoryDistribution = useMemo(() => {
    const categoriesById = new Map<number, { categoryName: string; count: number }>()
    categories.forEach((category) => {
      categoriesById.set(category.categoryId, { categoryName: category.categoryName, count: 0 })
    })
    products.forEach((product) => {
      const category = categoriesById.get(product.categoryId)
      if (category) {
        category.count += 1
      } else {
        categoriesById.set(product.categoryId, { categoryName: `Danh mục #${product.categoryId}`, count: 1 })
      }
    })
    return [...categoriesById.entries()]
      .map(([categoryId, value]) => ({ categoryId, ...value }))
      .sort((left, right) => right.count - left.count || left.categoryName.localeCompare(right.categoryName, 'vi'))
      .map((category, index) => ({
        ...category,
        color: CATEGORY_CHART_COLORS[index % CATEGORY_CHART_COLORS.length],
      }))
  }, [categories, products])
  const maxCategoryCount = Math.max(...categoryDistribution.map((category) => category.count), 0)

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
          <PermissionButton className="btn btn-small btn-secondary" onClick={() => setDialogProduct(item)} permissionCode="products.update" type="button">
            Sửa
          </PermissionButton>
          <PermissionButton className="btn btn-small btn-danger-ghost" onClick={() => void deleteProduct(item)} permissionCode="products.delete" type="button">
            Xóa
          </PermissionButton>
        </div>
      ),
    },
  ]

  return (
    <div className="dashboard-page products-page">
      <header className="dashboard-hero">
        <div className="dashboard-hero-copy">
          <span className="dashboard-hero-eyebrow">COMMERCIAL WMS · PRODUCT CATALOG</span>
          <h1>Sản phẩm</h1>
          <p>Quản lý SKU, thuộc tính, đơn vị quy đổi và trạng thái danh mục.</p>
        </div>
        <div className="products-hero-actions">
          <div className={`dashboard-sync-state${catalogsHaveError ? ' has-error' : ''}`} role="status">
            <span className="dashboard-sync-dot" />
            <span>
              <strong>{catalogsLoading ? 'Đang đồng bộ' : catalogsHaveError ? 'Cần kiểm tra kết nối' : 'Dữ liệu đã đồng bộ'}</strong>
              <small>{catalogsHaveError ? 'Một số danh mục chưa tải được' : 'Dữ liệu lấy trực tiếp từ API'}</small>
            </span>
          </div>
          <PermissionButton className="btn btn-primary" onClick={() => setDialogProduct(null)} permissionCode="products.create" type="button">
            <span className="button-plus">+</span> Thêm sản phẩm
          </PermissionButton>
        </div>
      </header>
      {notice ? <NoticeBanner message={notice} onDismiss={() => setNotice(null)} /> : null}
      {actionError ? <ErrorBanner message={actionError} /> : null}
      {query.error ? <ErrorBanner message={query.error} onRetry={query.reload} /> : null}
      {categoriesQuery.error ? <ErrorBanner message={`Không tải được danh mục: ${categoriesQuery.error}`} onRetry={categoriesQuery.reload} /> : null}
      {brandsQuery.error ? <ErrorBanner message={`Không tải được thương hiệu: ${brandsQuery.error}`} onRetry={brandsQuery.reload} /> : null}
      {unitsQuery.error ? <ErrorBanner message={`Không tải được đơn vị tính: ${unitsQuery.error}`} onRetry={unitsQuery.reload} /> : null}
      <div aria-label="Phân tích nhanh sản phẩm" className="products-overview-charts">
        <ProductSplitChart
          caption="Tình trạng kinh doanh trong danh mục."
          error={query.error}
          firstCount={activeProductCount}
          firstLabel="Đang hoạt động"
          firstTone="blue"
          loading={query.loading}
          secondCount={products.length - activeProductCount}
          secondLabel="Ngừng hoạt động"
          secondTone="neutral"
          title="Trạng thái sản phẩm"
          total={products.length}
        />
        <ProductSplitChart
          caption="Phân loại theo yêu cầu bảo quản."
          error={query.error}
          firstCount={perishableProductCount}
          firstLabel="Dễ hỏng"
          firstTone="amber"
          loading={query.loading}
          secondCount={products.length - perishableProductCount}
          secondLabel="Thông thường"
          secondTone="teal"
          title="Điều kiện bảo quản"
          total={products.length}
        />
      </div>
      <section aria-label="Phân tích danh mục sản phẩm" className="dashboard-panel products-analysis-panel">
        <div className="dashboard-panel-heading products-analysis-heading">
          <div>
            <span className="dashboard-section-eyebrow">CATALOG ANALYSIS</span>
            <h2>Cơ cấu sản phẩm theo danh mục</h2>
            <p>Phân bổ theo danh mục từ danh sách sản phẩm và dữ liệu danh mục API.</p>
          </div>
          <span className="products-result-count">
            <strong>{query.loading ? '…' : products.length.toLocaleString('vi-VN')}</strong>
            <span> sản phẩm</span>
          </span>
        </div>
        <ProductCategoryCharts
          categories={categoryDistribution}
          error={query.error || categoriesQuery.error}
          loading={query.loading || categoriesQuery.loading}
          total={products.length}
        />
        <div className="products-analysis-layout">
          <div className="products-category-analysis">
            {query.loading || categoriesQuery.loading ? (
              <p className="products-chart-state" role="status">Đang tải cơ cấu danh mục…</p>
            ) : query.error || categoriesQuery.error ? (
              <p className="products-chart-state is-error" role="alert">Không thể tải dữ liệu để phân tích danh mục.</p>
            ) : products.length === 0 ? (
              <p className="products-chart-state" role="status">Chưa có sản phẩm để phân tích.</p>
            ) : categoryDistribution.length === 0 ? (
              <p className="products-chart-state" role="status">API chưa trả về danh mục sản phẩm.</p>
            ) : (
              <div aria-label="Số sản phẩm theo danh mục" className="products-category-chart">
                {categoryDistribution.map((category) => {
                  const percentage = Math.round(category.count / products.length * 100)
                  const barWidth = maxCategoryCount === 0 ? 0 : category.count / maxCategoryCount * 100
                  return (
                    <div className="products-category-row" key={category.categoryId}>
                      <div className="products-category-meta">
                        <strong>{category.categoryName}</strong>
                        <span>{category.count.toLocaleString('vi-VN')} · {percentage}%</span>
                      </div>
                      <div aria-hidden="true" className="products-category-track">
                        <span style={{ width: `${barWidth}%`, background: category.color }} />
                      </div>
                    </div>
                  )
                })}
              </div>
            )}
          </div>
          <aside aria-label="Tình trạng tồn kho và lịch sử" className="products-analysis-sidebar">
            <section className="products-analysis-side-card">
              <div className="products-analysis-side-heading">
                <div>
                  <span className="dashboard-section-eyebrow">LIVE INVENTORY</span>
                  <h3>Tình trạng tồn kho</h3>
                </div>
                {!stockQuery.loading && !stockQuery.error && stockQuery.data
                  ? <span>{stockQuery.data.totalCount.toLocaleString('vi-VN')} dòng</span>
                  : null}
              </div>
              <p className="products-analysis-side-caption">Số liệu trong phạm vi kho được cấp quyền.</p>
              {stockQuery.loading ? (
                <p className="products-chart-state" role="status">Đang tải số dư tồn kho…</p>
              ) : stockQuery.error ? (
                <p className="products-chart-state is-error" role="alert">Không thể tải số liệu tồn kho: {stockQuery.error}</p>
              ) : !stockQuery.data || stockQuery.data.totalCount === 0 ? (
                <p className="products-chart-state" role="status">API hiện không có số dư tồn kho trong phạm vi tài khoản.</p>
              ) : (
                <div className="products-stock-summary">
                  <div><span>Tổng tồn</span><strong>{formatQuantity(stockQuery.data.totalOnHand)}</strong></div>
                  <div><span>Đang giữ</span><strong>{formatQuantity(stockQuery.data.totalReserved)}</strong></div>
                  <div><span>Khả dụng</span><strong>{formatQuantity(stockQuery.data.totalAvailable)}</strong></div>
                </div>
              )}
            </section>
            <ProductMovementChart
              error={transactionsQuery.error}
              loading={transactionsQuery.loading}
              totalCount={transactionsQuery.data?.totalCount ?? 0}
              transactions={transactionsQuery.data?.items ?? []}
            />
          </aside>
        </div>
      </section>
      <section aria-label="Danh sách sản phẩm" className="dashboard-panel products-list-panel">
        <div className="dashboard-panel-heading products-panel-heading">
          <div>
            <span className="dashboard-section-eyebrow">PRODUCT MASTER DATA</span>
            <h2>Danh sách sản phẩm</h2>
            <p>Mã hàng, danh mục, đơn vị cơ sở và trạng thái kinh doanh.</p>
          </div>
          <span aria-live="polite" className="products-result-count">
            <strong>{query.loading ? '…' : filtered.length.toLocaleString('vi-VN')}</strong>
            <span> / {products.length.toLocaleString('vi-VN')} sản phẩm</span>
          </span>
        </div>
        <div className="products-table-toolbar">
          <label className="search-box products-search">
            <span aria-hidden="true">⌕</span>
            <input
              aria-label="Tìm sản phẩm"
              onChange={(event) => setSearch(event.target.value)}
              placeholder="Tìm SKU, tên, mã vạch..."
              value={search}
            />
          </label>
          <div className="products-filter-group">
            <label className="products-filter-field">
              <span>Danh mục</span>
              <select aria-label="Lọc danh mục" onChange={(event) => setCategoryFilter(event.target.value)} value={categoryFilter}>
                <option value="all">Tất cả danh mục</option>
                {categories.map((category) => (
                  <option key={category.categoryId} value={category.categoryId}>
                    {category.categoryName}
                  </option>
                ))}
              </select>
            </label>
            <label className="products-filter-field">
              <span>Trạng thái</span>
              <select aria-label="Lọc theo trạng thái" onChange={(event) => setStatusFilter(event.target.value)} value={statusFilter}>
                <option value="all">Tất cả trạng thái</option>
                <option value="active">Đang hoạt động</option>
                <option value="inactive">Ngừng hoạt động</option>
              </select>
            </label>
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
