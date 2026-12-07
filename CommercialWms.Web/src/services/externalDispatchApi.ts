import { apiClient } from './apiClient'
import type {
  ExternalDispatchCreateRequest,
  ExternalDispatchListItemResponse,
  ExternalDispatchResponse,
  SaveExternalDispatchQualityInspectionRequest,
  ShipExternalDispatchRequest,
} from '../types/contracts'

function withQuery(path: string, values: Record<string, string | undefined>) {
  const query = new URLSearchParams()
  Object.entries(values).forEach(([key, value]) => {
    if (value !== undefined && value.length > 0) query.set(key, value)
  })
  const suffix = query.toString()
  return suffix.length > 0 ? `${path}?${suffix}` : path
}

export const externalDispatchRoutes = {
  dispatches: '/api/external-dispatches',
  dispatch: (id: number) => `/api/external-dispatches/${id}`,
  approve: (id: number) => `/api/external-dispatches/${id}/approve`,
  pick: (id: number) => `/api/external-dispatches/${id}/pick`,
  qualityInspection: (id: number) => `/api/external-dispatches/${id}/quality-inspection`,
  ship: (id: number) => `/api/external-dispatches/${id}/ship`,
  delivered: (id: number) => `/api/external-dispatches/${id}/delivered`,
  cancel: (id: number) => `/api/external-dispatches/${id}/cancel`,
}

export const externalDispatchApi = {
  dispatches: (status?: string) =>
    apiClient.get<ExternalDispatchListItemResponse[]>(
      withQuery(externalDispatchRoutes.dispatches, { status }),
    ),
  dispatch: (id: number) =>
    apiClient.get<ExternalDispatchResponse>(externalDispatchRoutes.dispatch(id)),
  create: (request: ExternalDispatchCreateRequest) =>
    apiClient.post<ExternalDispatchResponse>(externalDispatchRoutes.dispatches, request),
  approve: (id: number) =>
    apiClient.post<ExternalDispatchResponse>(externalDispatchRoutes.approve(id), {}),
  startPicking: (id: number) =>
    apiClient.post<ExternalDispatchResponse>(externalDispatchRoutes.pick(id), {}),
  saveQualityInspection: (id: number, request: SaveExternalDispatchQualityInspectionRequest) =>
    apiClient.put<ExternalDispatchResponse>(externalDispatchRoutes.qualityInspection(id), request),
  ship: (id: number, request: ShipExternalDispatchRequest) =>
    apiClient.post<ExternalDispatchResponse>(externalDispatchRoutes.ship(id), request),
  markDelivered: (id: number) =>
    apiClient.post<ExternalDispatchResponse>(externalDispatchRoutes.delivered(id), {}),
  cancel: (id: number) =>
    apiClient.post<ExternalDispatchResponse>(externalDispatchRoutes.cancel(id), {}),
}
