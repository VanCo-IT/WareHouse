import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { useApiQuery } from '../hooks/useApiQuery'
import { getErrorMessage } from '../services/apiClient'
import { notificationApi } from '../services/requestApi'
import type { NotificationSummary } from '../types/requests'

function NotificationCenter() {
  const [open, setOpen] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const notifications = useApiQuery<NotificationSummary>('/api/notifications')
  const summary = notifications.data
  const reload = notifications.reload

  useEffect(() => {
    function reloadNotifications() {
      reload()
    }
    window.addEventListener('notifications:reload', reloadNotifications)
    return () => window.removeEventListener('notifications:reload', reloadNotifications)
  }, [reload])

  async function markRead(id: number) {
    try {
      await notificationApi.markRead(id)
      notifications.reload()
    } catch (requestError) {
      setError(getErrorMessage(requestError))
    }
  }

  async function markAllRead() {
    try {
      await notificationApi.markAllRead()
      notifications.reload()
    } catch (requestError) {
      setError(getErrorMessage(requestError))
    }
  }

  return (
    <div className="notification-center">
      <button
        aria-expanded={open}
        aria-label={`Thông báo, ${summary?.unreadCount ?? 0} chưa đọc`}
        className="notification-toggle"
        onClick={() => {
          setOpen((current) => !current)
          setError(null)
          notifications.reload()
        }}
        type="button"
      >
        <span aria-hidden="true">♢</span>
        {summary && summary.unreadCount > 0 ? <span className="notification-count">{summary.unreadCount}</span> : null}
      </button>
      {open ? (
        <section className="notification-popover">
          <div className="notification-popover-heading">
            <strong>Thông báo</strong>
            {summary && summary.unreadCount > 0 ? <button className="text-button" onClick={() => void markAllRead()} type="button">Đọc tất cả</button> : null}
          </div>
          {error ? <p className="notification-error">{error}</p> : null}
          {notifications.loading ? <p className="notification-empty">Đang tải...</p> : null}
          {(summary?.items ?? []).map((item) => (
            <div className={`notification-item${item.readAt ? '' : ' is-unread'}`} key={item.notificationId}>
              <Link onClick={() => {
                if (!item.readAt) void markRead(item.notificationId)
                setOpen(false)
              }} to={item.link}>
                <strong>{item.title}</strong>
                <span>{item.message}</span>
                <small>{new Date(item.createdAt).toLocaleString()}</small>
              </Link>
              {!item.readAt ? <button aria-label="Đánh dấu đã đọc" className="text-button" onClick={() => void markRead(item.notificationId)} type="button">Đọc</button> : null}
            </div>
          ))}
          {!notifications.loading && summary?.items.length === 0 ? <p className="notification-empty">Không có thông báo.</p> : null}
        </section>
      ) : null}
    </div>
  )
}

export default NotificationCenter
