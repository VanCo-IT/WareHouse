import { apiClient } from './apiClient'
import type {
  NotificationSummary,
  RequestCreateRequest,
  RequestDraftUpdateRequest,
  RequestDetail,
  RequestListItem,
  StockTransferCreateRequest,
  StockTransferCreatedResponse,
  StockTransferOperation,
  StockTransferQualityOperation,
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
  updateDraft: (id: number, request: RequestDraftUpdateRequest) =>
    apiClient.put<RequestDetail>(`${requestPath}/${id}`, request),
  submit: (id: number, comment: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/submit`, { comment }),
  approve: (
    id: number,
    sourceWarehouseId: number | null,
    comment: string,
    lines?: Array<{ requestLineId: number; approvedQuantity: number }>,
  ) => apiClient.post<RequestDetail>(`${requestPath}/${id}/approve`, { sourceWarehouseId, comment, lines }),
  reject: (id: number, reason: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/reject`, { reason }),
  transferResponse: (id: number, accept: boolean, reason: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/transfer-response`, { accept, reason }),
  changeSource: (id: number, sourceWarehouseId: number, reason: string) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/change-source`, { sourceWarehouseId, reason }),
  createStockTransfer: (id: number, request: StockTransferCreateRequest) =>
    apiClient.post<StockTransferCreatedResponse>(`${requestPath}/${id}/stock-transfer`, request),
  ship: (id: number, request: StockTransferOperation) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/ship`, request),
  receive: (id: number, request: StockTransferOperation) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/receive`, request),
  recordQuality: (id: number, request: StockTransferQualityOperation) =>
    apiClient.post<RequestDetail>(`${requestPath}/${id}/quality`, request),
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
