import { useEffect, useState } from 'react'
import { AppRouter } from './routes/AppRouter'
import LoginPage from './pages/LoginPage'
import type { AuthenticatedUserResponse } from './pages/LoginPage'
import { apiClient } from './services/apiClient'
import { clearAccessToken, getAccessToken } from './services/authStore'

function App() {
  const [user, setUser] = useState<AuthenticatedUserResponse | null>(null)
  const [checkingSession, setCheckingSession] = useState(() => getAccessToken() !== null)
  const [sessionError, setSessionError] = useState<string | null>(null)

  const validateSession = async () => {
    setCheckingSession(true)
    setSessionError(null)
    try {
      const authenticatedUser = await apiClient.get<AuthenticatedUserResponse>('/api/auth/me')
      setUser(authenticatedUser)
    } catch (error) {
      if (getAccessToken()) {
        setSessionError(error instanceof Error ? error.message : 'Không thể xác thực phiên đăng nhập.')
      } else {
        setUser(null)
      }
    } finally {
      setCheckingSession(false)
    }
  }

  useEffect(() => {
    let active = true
    if (!getAccessToken()) {
      return () => {
        active = false
      }
    }

    void apiClient
      .get<AuthenticatedUserResponse>('/api/auth/me')
      .then((authenticatedUser) => {
        if (active) setUser(authenticatedUser)
      })
      .catch((error: unknown) => {
        if (active) {
          if (getAccessToken()) {
            setSessionError(error instanceof Error ? error.message : 'Không thể xác thực phiên đăng nhập.')
          }
        }
      })
      .finally(() => {
        if (active) setCheckingSession(false)
      })

    return () => {
      active = false
    }
  }, [])

  useEffect(() => {
    function handleExpiredSession() {
      setUser(null)
      setSessionError(null)
      setCheckingSession(false)
    }
    window.addEventListener('auth:expired', handleExpiredSession)
    return () => window.removeEventListener('auth:expired', handleExpiredSession)
  }, [])

  if (checkingSession) {
    return <main className="auth-screen"><p className="session-loading">Đang xác thực phiên đăng nhập...</p></main>
  }

  if (sessionError) {
    return (
      <main className="auth-screen">
        <section className="panel auth-panel">
          <div className="alert alert-error" role="alert">{sessionError}</div>
          <button className="btn btn-primary" onClick={() => void validateSession()} type="button">Thử lại</button>
          <button
            className="btn btn-secondary"
            onClick={() => {
              clearAccessToken()
              setUser(null)
              setSessionError(null)
            }}
            type="button"
          >Đăng nhập bằng tài khoản khác</button>
        </section>
      </main>
    )
  }

  if (!user) {
    return <LoginPage onAuthenticated={setUser} />
  }

  return (
    <AppRouter
      onLogout={() => {
        clearAccessToken()
        setUser(null)
      }}
      user={user}
    />
  )
}

export default App
