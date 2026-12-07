import { apiClient } from './apiClient'
import type {
  NotificationSummary,
  RequestCreateRequest,
  RequestDetail,
  RequestListItem,
} from '../types/requests'

const requestPath = '/api/requests'

export const requestApi = {
  list: (status?: string) =>
    apiClient.get<RequestListItem[]>(
      status ? `${requestPath}?status=${encodeURIComponent(status)}` : requestPath,
    ),
  get: (id: number) => apiClient.get<RequestDetail>(`${requestPath}/${id}`),
  create: (request: RequestCreateRequest) =>
    apiClient.post<RequestDetail>(requestPath, request),
  submit: (id: number, comment: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/submit`, { comment }),
  approve: (id: number, sourceWarehouseId: number | null, comment: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/approve`, { sourceWarehouseId, comment }),
  reject: (id: number, reason: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/reject`, { reason }),
  transferResponse: (id: number, accept: boolean, reason: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/transfer-response`, { accept, reason }),
  changeSource: (id: number, sourceWarehouseId: number, reason: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/change-source`, { sourceWarehouseId, reason }),
  start: (id: number, comment: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/start`, { comment }),
  cancel: (id: number, comment: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/cancel`, { comment }),
}

export const notificationApi = {
  get: () => apiClient.get<NotificationSummary>('/api/notifications'),
  markRead: (id: number) => apiClient.put<void>(`/api/notifications/${id}/read`, {}),
  markAllRead: () => apiClient.put<void>('/api/notifications/read-all', {}),
}
