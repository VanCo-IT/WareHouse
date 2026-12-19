import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { ApiError, apiClient, getErrorMessage } from '../services/apiClient'
import { setAccessToken } from '../services/authStore'

export interface AuthenticatedUserResponse {
  userId: number
  userName: string
  employeeId: number | null
  roles: string[]
  warehouseScopes: Array<{
    warehouseId: number
    warehouseCode: string
    warehouseName: string
    assignmentRole: string
  }>
  functionalPermissions: string[]
}

interface LoginResponse {
  accessToken: string
  expiresAtUtc: string
  user: AuthenticatedUserResponse
}

interface DemoLoginAccount {
  label: string
  userName: string
  password: string
}

interface LoginPageProps {
  onAuthenticated: (user: AuthenticatedUserResponse) => void
}

const quickLoginRoles = [
  { label: 'VanCoAdmin', accountLabel: 'VanCoAdmin' },
  { label: 'Admin', accountLabel: 'Quản trị viên' },
  { label: 'Manager', accountLabel: 'Quản lý kho Đồng Nai' },
  { label: 'Staff', accountLabel: 'Nhân viên kho' },
  { label: 'QualityControl', accountLabel: 'Kiểm soát chất lượng' },
] as const

const quickLoginUserNames = ['NVKhoTong', 'QLKhoTong'] as const

function isQuickLoginUserName(userName: string): userName is typeof quickLoginUserNames[number] {
  return quickLoginUserNames.some((quickLoginUserName) => quickLoginUserName === userName)
}

function LoginPage({ onAuthenticated }: LoginPageProps) {
  const [bootstrapMode, setBootstrapMode] = useState(false)
  const [userName, setUserName] = useState('')
  const [password, setPassword] = useState('')
  const [bootstrapKey, setBootstrapKey] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [demoAccounts, setDemoAccounts] = useState<DemoLoginAccount[]>([])
  const [centralWarehouseAccounts, setCentralWarehouseAccounts] = useState<DemoLoginAccount[]>([])
  const [demoError, setDemoError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    if (!import.meta.env.DEV) {
      return
    }

    let active = true
    void apiClient.get<DemoLoginAccount[]>('/api/auth/demo-accounts/central-warehouse')
      .then((accounts) => {
        if (active) {
          setCentralWarehouseAccounts(accounts.filter((account) =>
            isQuickLoginUserName(account.userName) && account.password,
          ))
        }
      })
      .catch((requestError: unknown) => {
        if (active && !(requestError instanceof ApiError && requestError.status === 404)) {
          setDemoError(`Không tải được tài khoản Demo: ${getErrorMessage(requestError)}`)
        }
      })

    return () => {
      active = false
    }
  }, [])

  useEffect(() => {
    if (!import.meta.env.DEV) {
      return
    }

    let active = true
    void apiClient.get<DemoLoginAccount[]>('/api/auth/demo-accounts')
      .then((accounts) => {
        if (active) {
          setDemoAccounts(accounts.filter((account) => account.userName && account.password))
        }
      })
      .catch((requestError: unknown) => {
        if (active && !(requestError instanceof ApiError && requestError.status === 404)) {
          setDemoError(`Không tải được tài khoản Demo: ${getErrorMessage(requestError)}`)
        }
      })

    return () => {
      active = false
    }
  }, [])

  async function quickLogin(account: DemoLoginAccount) {
    setError(null)
    setBusy(true)
    try {
      const result = await apiClient.post<LoginResponse>('/api/auth/login', {
        userName: account.userName,
        password: account.password,
      })
      setAccessToken(result.accessToken)
      onAuthenticated(result.user)
    } catch (requestError) {
      setError(
        requestError instanceof ApiError && requestError.status === 401
          ? 'Thông tin đăng nhập không hợp lệ.'
          : getErrorMessage(requestError),
      )
    } finally {
      setBusy(false)
    }
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setBusy(true)
    try {
      const result = bootstrapMode
        ? await apiClient.post<LoginResponse>('/api/auth/bootstrap-admin', {
            bootstrapKey,
            userName,
            password,
          })
        : await apiClient.post<LoginResponse>('/api/auth/login', { userName, password })
      setAccessToken(result.accessToken)
      onAuthenticated(result.user)
    } catch (requestError) {
      setError(
        requestError instanceof ApiError && requestError.status === 401
          ? 'Thông tin đăng nhập hoặc khóa khởi tạo không hợp lệ.'
          : getErrorMessage(requestError),
      )
    } finally {
      setBusy(false)
    }
  }

  return (
    <main className="auth-screen">
      <section className="panel auth-panel">
        <div className="brand-lockup auth-brand">
          <span className="brand-mark">CW</span>
          <span>
            <span className="brand-name">COMMERCIAL WMS</span>
            <span className="brand-subtitle">Warehouse platform</span>
          </span>
        </div>
        <h1>{bootstrapMode ? 'Khởi tạo quản trị viên' : 'Đăng nhập'}</h1>
        <p>
          {bootstrapMode
            ? 'Chỉ thực hiện một lần bằng khóa khởi tạo được cấu hình ngoài ứng dụng.'
            : 'Đăng nhập bằng tài khoản Commercial WMS của bạn.'}
        </p>
        <form className="form-stack" onSubmit={(event) => void submit(event)}>
          {error ? <div className="alert alert-error" role="alert">{error}</div> : null}
          {bootstrapMode ? (
            <label className="form-field">
              <span>Khóa khởi tạo</span>
              <input
                autoComplete="off"
                onChange={(event) => setBootstrapKey(event.target.value)}
                required
                type="password"
                value={bootstrapKey}
              />
            </label>
          ) : null}
          <label className="form-field">
            <span>Tên đăng nhập hoặc email</span>
            <input
              autoComplete="username"
              onChange={(event) => setUserName(event.target.value)}
              required
              value={userName}
            />
          </label>
          <label className="form-field">
            <span>Mật khẩu</span>
            <input
              autoComplete={bootstrapMode ? 'new-password' : 'current-password'}
              minLength={bootstrapMode ? 12 : undefined}
              onChange={(event) => setPassword(event.target.value)}
              required
              type="password"
              value={password}
            />
          </label>
          <button className="btn btn-primary auth-submit" disabled={busy} type="submit">
            {busy ? 'Đang xử lý...' : bootstrapMode ? 'Khởi tạo Admin' : 'Đăng nhập'}
          </button>
        </form>
        {import.meta.env.DEV && !bootstrapMode ? (
          <section aria-label="Đăng nhập nhanh" className="demo-login">
            <h2>Đăng nhập nhanh (Quick Demo Login)</h2>
            <p>Chọn tài khoản để đăng nhập qua API.</p>
            {demoError ? <div className="alert alert-error" role="alert">{demoError}</div> : null}
            {!demoError && demoAccounts.length + centralWarehouseAccounts.length === 0 ? (
              <p role="status">Tài khoản demo chưa được cấu hình trong môi trường Development.</p>
            ) : null}
            <div className="demo-login-list">
              {quickLoginRoles.map((role) => {
                const account = demoAccounts.find(({ label }) => label === role.accountLabel)
                return (
                  <button
                    className="demo-login-account"
                    disabled={!account}
                    key={role.label}
                    onClick={() => {
                      if (account) {
                        setUserName(account.userName)
                        setPassword(account.password)
                        setError(null)
                      }
                    }}
                    type="button"
                  >
                    <strong>{role.label}</strong>
                    <span>{account?.userName ?? 'Tài khoản demo chưa được cấu hình'}</span>
                  </button>
                )
              })}
              {quickLoginUserNames.map((userName) => {
                const account = centralWarehouseAccounts.find((demoAccount) => demoAccount.userName === userName)
                return (
                  <button
                    className="demo-login-account"
                    disabled={!account}
                    key={userName}
                    onClick={() => {
                      if (account) {
                        void quickLogin(account)
                      }
                    }}
                    type="button"
                  >
                    <strong>{userName}</strong>
                    <span>{account ? 'Đăng nhập nhanh' : 'Chưa cấu hình'}</span>
                  </button>
                )
              })}
            </div>
          </section>
        ) : null}
        <button
          className="text-button auth-mode-toggle"
          onClick={() => {
            setBootstrapMode((current) => !current)
            setError(null)
          }}
          type="button"
        >
          {bootstrapMode ? 'Quay lại đăng nhập' : 'Khởi tạo Admin lần đầu'}
        </button>
      </section>
    </main>
  )
}

export default LoginPage
