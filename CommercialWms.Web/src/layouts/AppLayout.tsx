import { useEffect, useRef, useState } from 'react'
import { NavLink, Outlet } from 'react-router-dom'
import type { PointerEvent } from 'react'
import type { AuthenticatedUserResponse } from '../pages/LoginPage'
import NotificationCenter from '../components/NotificationCenter'
import { Modal } from '../components/Ui'

interface NavigationItem {
  label: string
  path: string
  symbol: string
}

interface PinnedFeaturesState {
  userId: number
  paths: string[]
  error: string | null
}

const navigationItems: NavigationItem[] = [
  { label: 'Nhập hàng', path: '/receiving', symbol: 'NH' },
  { label: 'Xuất hàng', path: '/outbound', symbol: 'XH' },
  { label: 'Sản phẩm', path: '/products', symbol: 'SP' },
  { label: 'Yêu cầu kho', path: '/requests', symbol: 'YC' },
  { label: 'Tồn kho', path: '/inventory', symbol: 'TK' },
  { label: 'Kho và vị trí', path: '/warehouses', symbol: 'WH' },
  { label: 'Nhà cung cấp', path: '/suppliers', symbol: 'NCC' },
  { label: 'Xuất hàng ngoài', path: '/external-dispatches', symbol: 'XN' },
  { label: 'Báo cáo', path: '/reports', symbol: 'BC' },
  { label: 'Tổng quan', path: '/', symbol: 'OV' },
  { label: 'Khách hàng', path: '/customers', symbol: 'KH' },
  { label: 'Danh mục', path: '/categories', symbol: 'DM' },
  { label: 'Đơn vị tính', path: '/units', symbol: 'DV' },
  { label: 'Thương hiệu', path: '/brands', symbol: 'TH' },
  { label: 'Nhà sản xuất', path: '/manufacturers', symbol: 'NSX' },
  { label: 'Tiền tệ', path: '/currencies', symbol: 'TT' },
  { label: 'Quốc gia', path: '/countries', symbol: 'QG' },
  { label: 'System Administration', path: '/system-admin', symbol: 'SA' },
]

const testerPaths = new Set(['/products', '/receiving', '/outbound'])
const pinnedStorageKey = (userId: number) => `commercial-wms.pinned-features:${userId}`

function readPinnedFeatures(userId: number): PinnedFeaturesState {
  try {
    const stored = localStorage.getItem(pinnedStorageKey(userId))
    if (stored === null) {
      return { userId, paths: [], error: null }
    }

    const paths: unknown = JSON.parse(stored)
    if (!Array.isArray(paths) || paths.some((path) => typeof path !== 'string')) {
      return {
        userId,
        paths: [],
        error: 'Không thể đọc danh sách chức năng đã ghim do dữ liệu lưu không hợp lệ.',
      }
    }

    return { userId, paths, error: null }
  } catch {
    return {
      userId,
      paths: [],
      error: 'Không thể đọc tùy chọn ghim trên trình duyệt này.',
    }
  }
}

interface AppLayoutProps {
  user: AuthenticatedUserResponse
  onLogout: () => void
}

function AppLayout({ user, onLogout }: AppLayoutProps) {
  const isSystemAdmin = user.roles.includes('SystemAdmin')
  const isTester = user.roles.includes('VanCoTester')
  const visibleMenuItems = isSystemAdmin
    ? navigationItems.filter((item) => item.path === '/system-admin')
    : isTester
      ? navigationItems.filter((item) => testerPaths.has(item.path))
      : navigationItems.filter((item) => item.path !== '/system-admin')
  const [pinnedStates, setPinnedStates] = useState<Record<number, PinnedFeaturesState>>(() => ({
    [user.userId]: readPinnedFeatures(user.userId),
  }))
  const [pinActionPaths, setPinActionPaths] = useState<Record<number, string | null>>({})
  const [pinConfirmationPaths, setPinConfirmationPaths] = useState<Record<number, string | null>>({})
  const holdTimer = useRef<ReturnType<typeof setTimeout> | null>(null)
  const longPressTriggered = useRef(false)
  const pinnedState = pinnedStates[user.userId] ?? readPinnedFeatures(user.userId)
  const pinActionPath = pinActionPaths[user.userId] ?? null
  const pinConfirmationPath = pinConfirmationPaths[user.userId] ?? null

  useEffect(() => () => {
    if (holdTimer.current !== null) {
      clearTimeout(holdTimer.current)
    }
  }, [])

  const activePinnedPaths = pinnedState.userId === user.userId
    ? pinnedState.paths.filter((path) => visibleMenuItems.some((item) => item.path === path))
    : []
  const pinnedPathSet = new Set(activePinnedPaths)
  const orderedMenuItems = [
    ...activePinnedPaths.flatMap((path) => {
      const item = visibleMenuItems.find((candidate) => candidate.path === path)
      return item ? [item] : []
    }),
    ...visibleMenuItems.filter((item) => !pinnedPathSet.has(item.path)),
  ]

  function setCurrentPinAction(path: string | null) {
    setPinActionPaths((current) => ({ ...current, [user.userId]: path }))
  }

  function setCurrentPinConfirmation(path: string | null) {
    setPinConfirmationPaths((current) => ({ ...current, [user.userId]: path }))
  }

  function startLongPress(path: string, event: PointerEvent<HTMLAnchorElement>) {
    if (event.button !== 0) {
      return
    }
    if (holdTimer.current !== null) {
      clearTimeout(holdTimer.current)
    }
    longPressTriggered.current = false
    holdTimer.current = setTimeout(() => {
      longPressTriggered.current = true
      setCurrentPinAction(path)
    }, 600)
  }

  function cancelLongPress() {
    if (holdTimer.current !== null) {
      clearTimeout(holdTimer.current)
      holdTimer.current = null
    }
    longPressTriggered.current = false
  }

  function finishLongPress() {
    if (holdTimer.current !== null) {
      clearTimeout(holdTimer.current)
      holdTimer.current = null
    }
    if (longPressTriggered.current) {
      setTimeout(() => {
        longPressTriggered.current = false
      }, 0)
    }
  }

  function savePinnedPaths(paths: string[]) {
    const visiblePaths = new Set(visibleMenuItems.map((item) => item.path))
    const uniqueAllowedPaths = paths.filter((path, index) =>
      visiblePaths.has(path) && paths.indexOf(path) === index)
    try {
      localStorage.setItem(pinnedStorageKey(user.userId), JSON.stringify(uniqueAllowedPaths))
      setPinnedStates((current) => ({
        ...current,
        [user.userId]: { userId: user.userId, paths: uniqueAllowedPaths, error: null },
      }))
    } catch {
      setPinnedStates((current) => {
        const existing = current[user.userId] ?? pinnedState
        return {
          ...current,
          [user.userId]: {
            ...existing,
            error: 'Không thể lưu tùy chọn ghim trên trình duyệt này.',
          },
        }
      })
    }
  }

  function confirmPin() {
    if (pinConfirmationPath === null
      || !visibleMenuItems.some((item) => item.path === pinConfirmationPath)
      || pinnedPathSet.has(pinConfirmationPath)) {
      setCurrentPinConfirmation(null)
      return
    }

    savePinnedPaths([...activePinnedPaths, pinConfirmationPath])
    setCurrentPinConfirmation(null)
    setCurrentPinAction(null)
  }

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
          <span className="nav-label">
            {isSystemAdmin ? 'Quản trị ứng dụng' : isTester ? 'Khu vực kiểm thử' : 'Chức năng'}
          </span>
          {pinnedState.error ? <p className="nav-pin-error" role="alert">{pinnedState.error}</p> : null}
          {orderedMenuItems.map((item) => (
            <div className="nav-item-wrapper" key={item.path}>
              <NavLink
                className="nav-link"
                end={item.path === '/'}
                onClick={(event) => {
                  if (longPressTriggered.current) {
                    event.preventDefault()
                    event.stopPropagation()
                    longPressTriggered.current = false
                    return
                  }
                  setCurrentPinAction(null)
                }}
                onContextMenu={(event) => event.preventDefault()}
                onPointerCancel={cancelLongPress}
                onPointerDown={(event) => startLongPress(item.path, event)}
                onPointerLeave={cancelLongPress}
                onPointerUp={finishLongPress}
                to={item.path}
              >
                <span className="nav-symbol">{item.symbol}</span>
                <span className="nav-link-label">{item.label}</span>
                {pinnedPathSet.has(item.path)
                  ? <span aria-label="Đã ghim" className="nav-pin-indicator">★</span>
                  : null}
              </NavLink>
              {pinActionPath === item.path ? (
                <button
                  className="nav-pin-action"
                  onClick={() => {
                    if (pinnedPathSet.has(item.path)) {
                      savePinnedPaths(activePinnedPaths.filter((path) => path !== item.path))
                      setCurrentPinAction(null)
                    } else {
                      setCurrentPinConfirmation(item.path)
                    }
                  }}
                  type="button"
                >
                  {pinnedPathSet.has(item.path) ? 'Bỏ ghim chức năng' : 'Ghim chức năng'}
                </button>
              ) : null}
            </div>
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
            {!isSystemAdmin && !isTester ? <NotificationCenter /> : null}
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

      {pinConfirmationPath !== null ? (
        <Modal
          description="Chức năng này sẽ được đưa lên đầu danh sách của tài khoản hiện tại."
          onClose={() => setCurrentPinConfirmation(null)}
          title="Ghim chức năng"
        >
          <p className="pin-confirmation-message">Bạn có muốn ghim chức năng này không?</p>
          <div className="form-actions">
            <button
              className="btn btn-secondary"
              onClick={() => setCurrentPinConfirmation(null)}
              type="button"
            >
              Hủy
            </button>
            <button className="btn btn-primary" onClick={confirmPin} type="button">
              Xác nhận
            </button>
          </div>
        </Modal>
      ) : null}
    </div>
  )
}

export default AppLayout
