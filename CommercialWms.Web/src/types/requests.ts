export type WmsRequestType =
  | 'Inbound'
  | 'Outbound'
  | 'Transfer'
  | 'StockCount'
  | 'Disposal'
  | 'Discrepancy'

export type WmsRequestStatus =
  | 'Draft'
  | 'Pending'
  | 'Approved'
  | 'Rejected'
  | 'InProgress'
  | 'Completed'
  | 'Cancelled'

export interface RequestLineCreateRequest {
  productId: number
  unitId: number
  quantity: number
  notes: string | null
}

export interface RequestCreateRequest {
  requestType: WmsRequestType
  requesterWarehouseId: number | null
  sourceWarehouseId: number | null
  destinationWarehouseId: number | null
  originalRequestId: number | null
  reason: string
  lines: RequestLineCreateRequest[]
}

export interface RequestListItem {
  requestId: number
  requestNumber: string
  requestType: WmsRequestType
  status: WmsRequestStatus
  reason: string
  requesterWarehouseId: number | null
  requesterWarehouseCode: string | null
  sourceWarehouseId: number | null
  sourceWarehouseCode: string | null
  destinationWarehouseId: number | null
  destinationWarehouseCode: string | null
  requesterUserName: string
  lineCount: number
  createdAt: string
  updatedAt: string
}

export interface RequestDetail {
  request: RequestListItem
  lines: Array<{
    requestLineId: number
    productId: number
    sku: string
    productName: string
    unitId: number
    unitCode: string
    unitName: string
    quantity: number
    notes: string | null
  }>
  history: Array<{
    requestHistoryId: number
    userName: string | null
    actionName: string
    fromStatus: string | null
    toStatus: string | null
    comment: string | null
    createdAt: string
  }>
}

export interface NotificationSummary {
  unreadCount: number
  items: Array<{
    notificationId: number
    requestId: number | null
    title: string
    message: string
    link: string
    createdAt: string
    readAt: string | null
  }>
}
