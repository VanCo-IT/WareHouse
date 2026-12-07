import { apiClient } from './apiClient'
import type {
  ExpiryAlertRow,
  ReceiptReportResponse,
  ReportOverviewResponse,
  ReportPage,
  ShipmentReportResponse,
  SlowMovingRow,
  StockAlertRow,
  StockCountReportRow,
} from '../types/reports'

function withQuery(path: string, values: object) {
  const query = new URLSearchParams()
  Object.entries(values).forEach(([key, value]) => {
    if (value !== undefined && String(value).length > 0) query.set(key, String(value))
  })
  const suffix = query.toString()
  return suffix.length > 0 ? `${path}?${suffix}` : path
}

export const reportsApi = {
  overview: (filters: { fromDate?: string; toDate?: string; warehouseId?: number; productId?: number }) =>
    apiClient.get<ReportOverviewResponse>(withQuery('/api/reports/overview', filters)),
  receipts: (filters: ReportFilters & { supplierId?: number; status?: string; page: number; pageSize: number }) =>
    apiClient.get<ReceiptReportResponse>(withQuery('/api/reports/receipts', filters)),
  shipments: (filters: ReportFilters & { customerId?: number; status?: string; page: number; pageSize: number }) =>
    apiClient.get<ShipmentReportResponse>(withQuery('/api/reports/shipments', filters)),
  stockAlerts: (filters: ReportFilters & { quantityBasis: 'OnHand' | 'Available'; page: number; pageSize: number }) =>
    apiClient.get<ReportPage<StockAlertRow>>(withQuery('/api/reports/stock-alerts', filters)),
  expiryAlerts: (filters: ReportFilters & {
    asOfDate?: string
    expiryWithinDays: number
    quantityBasis: 'OnHand' | 'Available'
    page: number
    pageSize: number
  }) => apiClient.get<ReportPage<ExpiryAlertRow>>(withQuery('/api/reports/expiry-alerts', filters)),
  slowMoving: (filters: ReportFilters & { inactiveDays: number; asOfDate?: string; page: number; pageSize: number }) =>
    apiClient.get<ReportPage<SlowMovingRow>>(withQuery('/api/reports/slow-moving', filters)),
  stockCounts: (filters: ReportFilters & { status?: string; page: number; pageSize: number }) =>
    apiClient.get<ReportPage<StockCountReportRow>>(withQuery('/api/reports/stock-counts', filters)),
}

export interface ReportFilters {
  fromDate?: string
  toDate?: string
  warehouseId?: number
  productId?: number
}
