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
  | 'PartiallyFulfilled'
  | 'Shipped'
  | 'PartiallyReceived'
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
  originalRequestId: number | null
  sourceAssignmentVersion: number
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
    approvedQuantity: number | null
    shippedQuantity: number | null
    receivedQuantity: number
    qcAcceptedQuantity: number | null
    qcRejectedQuantity: number | null
    notes: string | null
    originalRequestLineId: number | null
  }>
  history: Array<{
    requestHistoryId: number
    userName: string | null
    actionName: string
    fromStatus: string | null
    toStatus: string | null
    comment: string | null
    createdAt: string
    warehouseId: number | null
    sourceAssignmentVersion: number | null
  }>
  stockTransfer: RequestStockTransfer | null
}

export interface RequestDraftUpdateRequest {
  reason: string
  lines: RequestLineCreateRequest[]
}

export interface RequestStockTransfer {
  transferId: number
  transferNumber: string
  status: string
  details: RequestStockTransferDetail[]
}

export interface RequestStockTransferAllocationOptions {
  sourceWarehouseId: number
  destinationWarehouseId: number
  destinationBins: Array<{
    binId: number
    binCode: string
  }>
}

export interface RequestStockTransferDetail {
  transferDetailId: number
  requestLineId: number
  productId: number
  sku: string
  productName: string
  unitId: number
  unitCode: string
  lotId: number
  lotCode: string
  sourceBinId: number
  sourceBinCode: string
  destinationBinId: number
  destinationBinCode: string
  requestedQuantity: number
  shippedQuantity: number | null
  receivedQuantity: number
  qcAcceptedQuantity: number | null
  qcRejectedQuantity: number | null
}

export interface StockTransferCreateRequest {
  details: Array<{
    requestLineId: number
    lotId: number
    sourceBinId: number
    destinationBinId: number
    quantity: number
  }>
}

export interface StockTransferOperation {
  operationId: string
  comment: string
  details: Array<{
    transferDetailId: number
    quantity: number
  }>
}

export interface StockTransferQualityOperation {
  operationId: string
  comment: string
  details: Array<{
    transferDetailId: number
    qcAcceptedQuantity: number
    qcRejectedQuantity: number
  }>
}

export interface StockTransferCreatedResponse {
  transferId: number
  transferNumber: string
  requestId: number
  status: string
  detailCount: number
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
