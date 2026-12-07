import { NavLink, Outlet } from 'react-router-dom'
import type { AuthenticatedUserResponse } from '../pages/LoginPage'
import NotificationCenter from '../components/NotificationCenter'

const catalogItems = [
  { label: 'Quốc gia', path: '/countries', symbol: 'QG' },
  { label: 'Tiền tệ', path: '/currencies', symbol: 'TT' },
  { label: 'Đơn vị tính', path: '/units', symbol: 'DV' },
  { label: 'Nhà sản xuất', path: '/manufacturers', symbol: 'NSX' },
  { label: 'Danh mục', path: '/categories', symbol: 'DM' },
  { label: 'Thương hiệu', path: '/brands', symbol: 'TH' },
  { label: 'Sản phẩm', path: '/products', symbol: 'SP' },
  { label: 'Nhà cung cấp', path: '/suppliers', symbol: 'NCC' },
  { label: 'Khách hàng', path: '/customers', symbol: 'KH' },
]

const operationalItems = [
  { label: 'Yêu cầu kho', path: '/requests', symbol: 'YC' },
  { label: 'Nhập hàng', path: '/receiving', symbol: 'NH' },
  { label: 'Tồn kho', path: '/inventory', symbol: 'TK' },
  { label: 'Xuất hàng', path: '/outbound', symbol: 'XH' },
  { label: 'Xuất hàng ngoài', path: '/external-dispatches', symbol: 'XN' },
]

const plannedItems = [
  { label: 'Báo cáo', path: '/reports', symbol: 'BC' },
  { label: 'Cài đặt', path: '/settings', symbol: 'CD' },
]

interface AppLayoutProps {
  user: AuthenticatedUserResponse
  onLogout: () => void
}

function AppLayout({ user, onLogout }: AppLayoutProps) {
  return (
    <div className="app-shell">
      <aside className="sidebar">
        <NavLink className="brand-lockup" to="/" aria-label="Commercial WMS - Tổng quan">
          <span className="brand-mark">CW</span>
          <span>
            <span className="brand-name">COMMERCIAL WMS</span>
            <span className="brand-subtitle">Warehouse platform</span>
          </span>
        </NavLink>

        <nav className="sidebar-nav" aria-label="Điều hướng chính">
          <span className="nav-label">Không gian làm việc</span>
          <NavLink className="nav-link" end to="/">
            <span className="nav-symbol">OV</span>
            <span className="nav-link-label">Tổng quan</span>
          </NavLink>

          <span className="nav-label">Quản lý kho</span>
          <NavLink className="nav-link" to="/warehouses">
            <span className="nav-symbol">WH</span>
            <span className="nav-link-label">Kho và vị trí</span>
          </NavLink>
          {user.roles.includes('Admin') ? (
            <NavLink className="nav-link" to="/admin">
              <span className="nav-symbol">AD</span>
              <span className="nav-link-label">Quản trị hệ thống</span>
            </NavLink>
          ) : null}

          <span className="nav-label">Danh mục</span>
          {catalogItems.map((item) => (
            <NavLink className="nav-link" key={item.path} to={item.path}>
              <span className="nav-symbol">{item.symbol}</span>
              <span className="nav-link-label">{item.label}</span>
            </NavLink>
          ))}

          <span className="nav-label">Nghiệp vụ</span>
          {operationalItems.map((item) => (
            <NavLink className="nav-link" key={item.path} to={item.path}>
              <span className="nav-symbol">{item.symbol}</span>
              <span className="nav-link-label">{item.label}</span>
            </NavLink>
          ))}
          {plannedItems.map((item) => (
            <NavLink className="nav-link" key={item.path} to={item.path}>
              <span className="nav-symbol">{item.symbol}</span>
              <span className="nav-link-label">{item.label}</span>
              <span className="nav-status">Đang phát triển</span>
            </NavLink>
          ))}
        </nav>

        <div className="sidebar-footer">
          <strong>Commercial WMS</strong>
          <br />
          Kết nối API qua proxy phát triển
        </div>
      </aside>

      <div className="workspace">
        <header className="topbar">
          <div className="topbar-context">
            Không gian / <strong>Quản trị kho</strong>
          </div>
          <div className="user-chip">
            <NotificationCenter />
            <span className="user-avatar">QT</span>
            <span>
              <strong>{user.userName}</strong>
              <span className="user-role">{user.roles.join(', ') || 'Người dùng'}</span>
            </span>
            <button className="text-button" onClick={onLogout} type="button">Đăng xuất</button>
          </div>
        </header>
        <main className="main-content">
          <Outlet />
        </main>
      </div>
    </div>
  )
}

export default AppLayout
