import type { ReactNode } from 'react'

export type IconName =
  | 'overview'
  | 'receiving'
  | 'outbound'
  | 'product'
  | 'request'
  | 'inventory'
  | 'warehouse'
  | 'supplier'
  | 'external'
  | 'report'
  | 'customer'
  | 'category'
  | 'unit'
  | 'brand'
  | 'manufacturer'
  | 'currency'
  | 'country'
  | 'admin'
  | 'clock'

const iconShapes: Record<IconName, ReactNode> = {
  overview: <><rect x="3.5" y="3.5" width="7" height="7" rx="1.5" /><rect x="13.5" y="3.5" width="7" height="7" rx="1.5" /><rect x="3.5" y="13.5" width="7" height="7" rx="1.5" /><rect x="13.5" y="13.5" width="7" height="7" rx="1.5" /></>,
  receiving: <><path d="M12 3v11m0 0 4-4m-4 4-4-4" /><path d="M5 14v5a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2v-5" /></>,
  outbound: <><path d="M12 21V10m0 0 4 4m-4-4-4 4" /><path d="M5 10V5a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2v5" /></>,
  product: <><path d="m12 3 8 4.5v9L12 21l-8-4.5v-9L12 3Z" /><path d="m4.5 7.5 7.5 4 7.5-4M12 12v9" /></>,
  request: <><path d="M7 3.5h8l4 4V20a1 1 0 0 1-1 1H7a2 2 0 0 1-2-2V5.5a2 2 0 0 1 2-2Z" /><path d="M15 3.5V8h4M8 12h8M8 16h8" /></>,
  inventory: <><path d="m12 3 8 4.5v9L12 21l-8-4.5v-9L12 3Z" /><path d="m4.5 7.5 7.5 4 7.5-4M12 12v9" /><path d="M8 5.2 16 9.5" /></>,
  warehouse: <><path d="m3 9 9-6 9 6v11a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V9Z" /><path d="M8 21v-7h8v7M8 9h.01M12 9h.01M16 9h.01" /></>,
  supplier: <><path d="M3 6h11v12H3zM14 10h4l3 3v5h-7" /><circle cx="7.5" cy="18" r="1.8" /><circle cx="17.5" cy="18" r="1.8" /></>,
  external: <><path d="M3 7h12v11H3zM15 11h4l2 3v4h-6" /><circle cx="7" cy="18" r="1.7" /><circle cx="18" cy="18" r="1.7" /><path d="M9 3h7m-3-3 3 3-3 3" /></>,
  report: <><path d="M4 20V10m6 10V4m6 16v-7m5 7H2" /></>,
  customer: <><circle cx="9" cy="8" r="3.5" /><path d="M2.5 20a6.5 6.5 0 0 1 13 0M16 5.5a3.5 3.5 0 0 1 0 6.8M18 14a5 5 0 0 1 3.5 5" /></>,
  category: <><path d="m12 3 9 5-9 5-9-5 9-5Z" /><path d="m3 12 9 5 9-5M3 16l9 5 9-5" /></>,
  unit: <><path d="M4 4h16v16H4zM8 4v4m4-4v2m4-2v4m-8 4v4m4-4v2m4-2v4" /></>,
  brand: <><path d="M4 4h16v17l-8-4-8 4V4Z" /><path d="M8 8h8" /></>,
  manufacturer: <><path d="M3 21V10l6 3V9l6 4V5l6-3v19H3Z" /><path d="M7 17h1m4 0h1m4 0h1" /></>,
  currency: <><circle cx="12" cy="12" r="9" /><path d="M15.5 8.5c-.7-.8-1.8-1.2-3.1-1.2-1.7 0-2.9.9-2.9 2.2 0 3.5 6.1 1.4 6.1 4.8 0 1.3-1.2 2.3-3.1 2.3-1.4 0-2.6-.5-3.4-1.4M12 5.5v13" /></>,
  country: <><circle cx="12" cy="12" r="9" /><path d="M3.5 12h17M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18" /></>,
  admin: <><path d="M12 3 20 6v5c0 5-3.4 8.4-8 10-4.6-1.6-8-5-8-10V6l8-3Z" /><path d="m9 12 2 2 4-4" /></>,
  clock: <><circle cx="12" cy="12" r="9" /><path d="M12 7v5l3 2" /></>,
}

export function Icon({ name, size = 18 }: { name: IconName; size?: number }) {
  return (
    <svg
      aria-hidden="true"
      fill="none"
      focusable="false"
      height={size}
      stroke="currentColor"
      strokeLinecap="round"
      strokeLinejoin="round"
      strokeWidth="1.7"
      viewBox="0 0 24 24"
      width={size}
    >
      {iconShapes[name]}
    </svg>
  )
}

export interface ResourceOverviewMetric {
  label: string
  value: string
  tone?: 'blue' | 'teal' | 'amber' | 'violet'
}

export function ResourceOverview({
  icon,
  title,
  description,
  metrics,
}: {
  icon: IconName
  title: string
  description: string
  metrics: ResourceOverviewMetric[]
}) {
  return (
    <section className="resource-overview">
      <div className="resource-overview-intro">
        <span className="resource-overview-icon"><Icon name={icon} size={21} /></span>
        <span>
          <strong>{title}</strong>
          <small>{description}</small>
        </span>
      </div>
      <div className="resource-overview-metrics">
        {metrics.map((metric) => (
          <div className={`resource-overview-metric resource-overview-${metric.tone ?? 'blue'}`} key={metric.label}>
            <strong>{metric.value}</strong>
            <span>{metric.label}</span>
          </div>
        ))}
      </div>
    </section>
  )
}

interface PageHeadingProps {
  eyebrow?: string
  title: string
  description: string
  action?: ReactNode
}

export function PageHeading({ eyebrow = 'Danh mục', title, description, action }: PageHeadingProps) {
  return (
    <div className="page-heading">
      <div>
        <div className="eyebrow">{eyebrow}</div>
        <h1 className="page-title">{title}</h1>
        <p className="page-subtitle">{description}</p>
      </div>
      {action ? <div className="page-heading-action">{action}</div> : null}
    </div>
  )
}

export interface TableColumn<T> {
  key: string
  title: string
  render: (row: T) => ReactNode
  align?: 'left' | 'right' | 'center'
}

interface DataTableProps<T> {
  columns: TableColumn<T>[]
  rows: T[]
  getKey: (row: T) => string | number
  loading: boolean
  emptyMessage: string
}

export function DataTable<T>({
  columns,
  rows,
  getKey,
  loading,
  emptyMessage,
}: DataTableProps<T>) {
  return (
    <div className="table-scroll">
      <table className="data-table">
        <thead>
          <tr>
            {columns.map((column) => (
              <th className={`align-${column.align ?? 'left'}`} key={column.key} scope="col">
                {column.title}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {loading ? (
            <tr>
              <td className="table-message" colSpan={columns.length}>
                <span className="spinner" aria-hidden="true" />
                Đang tải dữ liệu...
              </td>
            </tr>
          ) : rows.length === 0 ? (
            <tr>
              <td className="table-message" colSpan={columns.length}>
                {emptyMessage}
              </td>
            </tr>
          ) : (
            rows.map((row) => (
              <tr key={getKey(row)}>
                {columns.map((column) => (
                  <td className={`align-${column.align ?? 'left'}`} key={column.key}>
                    {column.render(row)}
                  </td>
                ))}
              </tr>
            ))
          )}
        </tbody>
      </table>
    </div>
  )
}

interface ModalProps {
  title: string
  description?: string
  onClose: () => void
  children: ReactNode
  wide?: boolean
  className?: string
}

export function Modal({ title, description, onClose, children, wide = false, className }: ModalProps) {
  return (
    <div
      className="modal-backdrop"
      onMouseDown={(event) => {
        if (event.target === event.currentTarget) {
          onClose()
        }
      }}
      role="presentation"
    >
      <section
        aria-labelledby="modal-title"
        aria-modal="true"
        className={`modal-panel${wide ? ' modal-wide' : ''}${className ? ` ${className}` : ''}`}
        role="dialog"
      >
        <div className="modal-heading">
          <div>
            <h2 id="modal-title">{title}</h2>
            {description ? <p>{description}</p> : null}
          </div>
          <button aria-label="Đóng" className="icon-button" onClick={onClose} type="button">
            ×
          </button>
        </div>
        {children}
      </section>
    </div>
  )
}

export function ErrorBanner({ message, onRetry }: { message: string; onRetry?: () => void }) {
  return (
    <div className="alert alert-error" role="alert">
      <span>{message}</span>
      {onRetry ? (
        <button className="text-button" onClick={onRetry} type="button">
          Thử lại
        </button>
      ) : null}
    </div>
  )
}

export function NoticeBanner({ message, onDismiss }: { message: string; onDismiss: () => void }) {
  return (
    <div className="alert alert-success" role="status">
      <span>{message}</span>
      <button aria-label="Đóng thông báo" className="icon-button" onClick={onDismiss} type="button">
        ×
      </button>
    </div>
  )
}

export function ValidationSummary({ messages }: { messages: string[] }) {
  if (messages.length === 0) {
    return null
  }

  return (
    <div className="alert alert-error validation-summary" role="alert">
      <ul>
        {messages.map((message, index) => (
          <li key={`${message}-${index}`}>{message}</li>
        ))}
      </ul>
    </div>
  )
}

export function StatusBadge({ active }: { active: boolean }) {
  return (
    <span className={`status-badge ${active ? 'status-active' : 'status-inactive'}`}>
      <span className="status-dot" />
      {active ? 'Đang hoạt động' : 'Ngừng hoạt động'}
    </span>
  )
}

export function EmptyState({ title, detail }: { title: string; detail: string }) {
  return (
    <div className="empty-state">
      <span className="empty-mark">—</span>
      <strong>{title}</strong>
      <span>{detail}</span>
    </div>
  )
}

export function FieldError({ message }: { message?: string }) {
  return message ? <span className="field-error">{message}</span> : null
}
