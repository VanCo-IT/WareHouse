export interface ReportPage<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
}

export interface ReportOverviewResponse {
  postedReceiptCount: number
  shippedDeliveryCount: number
  inventoryBalanceCount: number
  transactions: { transactionType: string; count: number }[]
  stockByProduct: ReportProductStock[]
}

export interface ReportProductStock {
  productId: number
  sku: string
  productName: string
  baseUnitCode: string | null
  quantityOnHand: number
  quantityReserved: number
  quantityAvailable: number
}

export interface ReceiptReportRow {
  goodsReceiptId: number
  receiptNumber: string
  receivedAt: string
  status: string
  poNumber: string
  supplierId: number
  supplierCode: string
  supplierName: string
  warehouseId: number
  warehouseCode: string
  warehouseName: string
  productId: number
  sku: string
  productName: string
  unitId: number
  unitCode: string
  receivedQuantity: number
  acceptedQuantity: number
  rejectedQuantity: number
}

export interface ShipmentReportRow {
  deliveryId: number
  deliveryNumber: string
  shippedAt: string
  deliveryStatus: string
  salesOrderNumber: string
  customerId: number
  customerCode: string
  customerName: string
  warehouseId: number
  warehouseCode: string
  warehouseName: string
  productId: number
  sku: string
  productName: string
  unitId: number
  unitCode: string
  shippedQuantity: number
}

export interface ReportUnitQuantitySummary {
  unitId: number
  unitCode: string
  receivedQuantity: number
  acceptedQuantity: number
  rejectedQuantity: number
  shippedQuantity: number
}

export interface ReceiptReportResponse extends ReportPage<ReceiptReportRow> {
  quantitiesByUnit: ReportUnitQuantitySummary[]
}

export interface ShipmentReportResponse extends ReportPage<ShipmentReportRow> {
  quantitiesByUnit: ReportUnitQuantitySummary[]
}

export interface StockAlertRow {
  alertType: string
  quantityBasis: string
  productId: number
  sku: string
  productName: string
  warehouseId: number
  warehouseCode: string
  warehouseName: string
  quantity: number
  threshold: number | null
}

export interface ExpiryAlertRow {
  alertType: string
  quantityBasis: string
  productId: number
  sku: string
  productName: string
  lotId: number
  lotCode: string
  warehouseId: number
  warehouseCode: string
  warehouseName: string
  expiryDate: string
  daysUntilExpiry: number
  quantityOnHand: number
  quantityReserved: number
  quantityAvailable: number
}

export interface SlowMovingRow {
  productId: number
  sku: string
  productName: string
  lotId: number
  lotCode: string
  warehouseId: number
  warehouseCode: string
  warehouseName: string
  quantityOnHand: number
  quantityReserved: number
  quantityAvailable: number
  lastNonTransferMovementAt: string | null
  daysSinceLastMovement: number | null
}

export interface StockCountReportRow {
  stockCountId: number
  stockCountNumber: string
  countDate: string
  status: string
  warehouseId: number
  warehouseCode: string
  warehouseName: string
  stockCountDetailId: number
  lotId: number
  lotCode: string
  productId: number
  sku: string
  productName: string
  binId: number
  binCode: string
  systemQuantity: number
  actualQuantity: number | null
  differenceQuantity: number | null
}
