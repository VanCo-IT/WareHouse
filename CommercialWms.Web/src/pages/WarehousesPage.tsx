import { useMemo, useState } from 'react'
import type { FormEvent, ReactNode } from 'react'
import {
  DataTable,
  ErrorBanner,
  Modal,
  NoticeBanner,
  PageHeading,
  StatusBadge,
  ValidationSummary,
} from '../components/Ui'
import { ApiError, getErrorMessage } from '../services/apiClient'
import { useApiQuery } from '../hooks/useApiQuery'
import { warehouseApi, warehouseRoutes } from '../services/warehouseApi'
import './WarehousesPage.css'
import type {
  WarehouseAisleNodeResponse,
  WarehouseBinResponse,
  WarehouseRackNodeResponse,
  WarehouseResponse,
  WarehouseShelfNodeResponse,
  WarehouseStructureResponse,
  WarehouseZoneNodeResponse,
} from '../types/contracts'

type LocationKind = 'zone' | 'aisle' | 'rack' | 'shelf' | 'bin'

const EMPTY_WAREHOUSES: WarehouseResponse[] = []

interface LocationItem {
  kind: LocationKind
  id: number
  parentId: number
  code: string
  name?: string
  capacity?: number | null
  isActive?: boolean
}

interface WarehouseLocationRow {
  item: LocationItem
  depth: number
  parentLabel: string
}

interface ParentOption {
  id: number
  label: string
}

interface LocationDefinition {
  label: string
  singular: string
  parentLabel: string
  parentKind: LocationKind | 'warehouse'
  codeLabel: string
  codeMaxLength: number
  nameMaxLength?: number
}

const locationDefinitions: Record<LocationKind, LocationDefinition> = {
  zone: {
    label: 'Khu vực',
    singular: 'khu vực',
    parentLabel: 'Kho',
    parentKind: 'warehouse',
    codeLabel: 'Mã khu vực',
    codeMaxLength: 30,
    nameMaxLength: 100,
  },
  aisle: {
    label: 'Dãy',
    singular: 'dãy',
    parentLabel: 'Khu vực',
    parentKind: 'zone',
    codeLabel: 'Mã dãy',
    codeMaxLength: 30,
  },
  rack: {
    label: 'Kệ',
    singular: 'kệ',
    parentLabel: 'Dãy',
    parentKind: 'aisle',
    codeLabel: 'Mã kệ',
    codeMaxLength: 30,
  },
  shelf: {
    label: 'Kệ con',
    singular: 'kệ con',
    parentLabel: 'Kệ',
    parentKind: 'rack',
    codeLabel: 'Mã kệ con',
    codeMaxLength: 30,
  },
  bin: {
    label: 'Vị trí',
    singular: 'vị trí',
    parentLabel: 'Kệ con',
    parentKind: 'shelf',
    codeLabel: 'Mã vị trí',
    codeMaxLength: 30,
  },
}

function mapZone(zone: WarehouseZoneNodeResponse, warehouseId: number): LocationItem {
  return {
    kind: 'zone',
    id: zone.zoneId,
    parentId: warehouseId,
    code: zone.zoneCode,
    name: zone.zoneName,
  }
}

function mapAisle(aisle: WarehouseAisleNodeResponse, zoneId: number): LocationItem {
  return { kind: 'aisle', id: aisle.aisleId, parentId: zoneId, code: aisle.aisleCode }
}

function mapRack(rack: WarehouseRackNodeResponse, aisleId: number): LocationItem {
  return { kind: 'rack', id: rack.rackId, parentId: aisleId, code: rack.rackCode }
}

function mapShelf(shelf: WarehouseShelfNodeResponse, rackId: number): LocationItem {
  return { kind: 'shelf', id: shelf.shelfId, parentId: rackId, code: shelf.shelfCode }
}

function mapBin(bin: WarehouseBinResponse): LocationItem {
  return {
    kind: 'bin',
    id: bin.binId,
    parentId: bin.shelfId,
    code: bin.binCode,
    capacity: bin.capacity,
    isActive: bin.isActive,
  }
}

function warehouseTypeLabel(type: WarehouseResponse['warehouseType']) {
  switch (type) {
    case 'Central':
      return 'Kho trung tâm'
    case 'Branch':
      return 'Kho chi nhánh'
    case 'Unclassified':
      return 'Chưa phân loại'
  }
}

interface WarehouseFormProps {
  warehouse: WarehouseResponse | null
  onClose: () => void
  onSaved: (warehouse: WarehouseResponse) => void
}

function WarehouseDialog({ warehouse, onClose, onSaved }: WarehouseFormProps) {
  const [code, setCode] = useState(warehouse?.warehouseCode ?? '')
  const [name, setName] = useState(warehouse?.warehouseName ?? '')
  const [address, setAddress] = useState(warehouse?.address ?? '')
  const [isActive, setIsActive] = useState(warehouse?.isActive ?? true)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [validationMessages, setValidationMessages] = useState<string[]>([])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setValidationMessages([])
    const values = {
      warehouseCode: code.trim(),
      warehouseName: name.trim(),
      address: address.trim(),
      isActive,
    }
    const errors: string[] = []
    if (!values.warehouseCode || values.warehouseCode.length > 30) {
      errors.push('Mã kho phải có từ 1 đến 30 ký tự.')
    }
    if (!values.warehouseName || values.warehouseName.length > 150) {
      errors.push('Tên kho phải có từ 1 đến 150 ký tự.')
    }
    if (!values.address || values.address.length > 300) {
      errors.push('Địa chỉ kho phải có từ 1 đến 300 ký tự.')
    }
    if (errors.length) {
      setValidationMessages(errors)
      return
    }

    setSaving(true)
    try {
      const saved = warehouse
        ? await warehouseApi.updateWarehouse(warehouse.warehouseId, values)
        : await warehouseApi.createWarehouse(values)
      onSaved(saved)
    } catch (saveError) {
      setError(getErrorMessage(saveError))
      if (saveError instanceof ApiError) {
        setValidationMessages(Object.values(saveError.validationErrors).flat())
      }
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal
      description="Thông tin kho được lưu bằng API kho hàng."
      onClose={onClose}
      title={warehouse ? 'Cập nhật kho hàng' : 'Thêm kho hàng'}
    >
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        <ValidationSummary messages={validationMessages} />
        <label className="form-field">
          <span>Mã kho <b>*</b></span>
          <input autoFocus maxLength={30} onChange={(event) => setCode(event.target.value)} required value={code} />
        </label>
        <label className="form-field">
          <span>Tên kho <b>*</b></span>
          <input maxLength={150} onChange={(event) => setName(event.target.value)} required value={name} />
        </label>
        <label className="form-field">
          <span>Địa chỉ <b>*</b></span>
          <textarea maxLength={300} onChange={(event) => setAddress(event.target.value)} required rows={3} value={address} />
        </label>
        <label className="checkbox-field">
          <input checked={isActive} onChange={(event) => setIsActive(event.target.checked)} type="checkbox" />
          <span>Đang hoạt động</span>
        </label>
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Hủy</button>
          <button className="btn btn-primary" disabled={saving} type="submit">
            {saving ? 'Đang lưu…' : 'Lưu kho'}
          </button>
        </div>
      </form>
    </Modal>
  )
}

interface LocationDialogProps {
  kind: LocationKind
  location: LocationItem | null
  parentOptions: ParentOption[]
  initialParentId: number
  onClose: () => void
  onSaved: () => void
}

function LocationDialog({
  kind,
  location,
  parentOptions,
  initialParentId,
  onClose,
  onSaved,
}: LocationDialogProps) {
  const definition = locationDefinitions[kind]
  const [code, setCode] = useState(location?.code ?? '')
  const [name, setName] = useState(location?.name ?? '')
  const [parentId, setParentId] = useState(String(location?.parentId ?? initialParentId))
  const [capacity, setCapacity] = useState(
    location?.capacity === null || location?.capacity === undefined ? '' : String(location.capacity),
  )
  const [isActive, setIsActive] = useState(location?.isActive ?? true)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [validationMessages, setValidationMessages] = useState<string[]>([])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setValidationMessages([])
    const parent = Number(parentId)
    const normalizedCode = code.trim()
    const errors: string[] = []
    if (!Number.isInteger(parent) || parent < 1 || !parentOptions.some((option) => option.id === parent)) {
      errors.push(`Vui lòng chọn ${definition.parentLabel.toLocaleLowerCase('vi')} hợp lệ.`)
    }
    if (!normalizedCode || normalizedCode.length > definition.codeMaxLength) {
      errors.push(`${definition.codeLabel} phải có từ 1 đến ${definition.codeMaxLength} ký tự.`)
    }
    if (definition.nameMaxLength && (!name.trim() || name.trim().length > definition.nameMaxLength)) {
      errors.push(`Tên khu vực phải có từ 1 đến ${definition.nameMaxLength} ký tự.`)
    }
    const parsedCapacity = capacity.trim() ? Number(capacity) : null
    if (kind === 'bin' && parsedCapacity !== null && (!Number.isFinite(parsedCapacity) || parsedCapacity <= 0)) {
      errors.push('Sức chứa phải là số dương hoặc để trống.')
    }
    if (errors.length) {
      setValidationMessages(errors)
      return
    }

    setSaving(true)
    try {
      const id = location?.id
      switch (kind) {
        case 'zone': {
          const request = { warehouseId: parent, zoneCode: normalizedCode, zoneName: name.trim() }
          if (id === undefined) await warehouseApi.createZone(request)
          else await warehouseApi.updateZone(id, request)
          break
        }
        case 'aisle': {
          const request = { zoneId: parent, aisleCode: normalizedCode }
          if (id === undefined) await warehouseApi.createAisle(request)
          else await warehouseApi.updateAisle(id, request)
          break
        }
        case 'rack': {
          const request = { aisleId: parent, rackCode: normalizedCode }
          if (id === undefined) await warehouseApi.createRack(request)
          else await warehouseApi.updateRack(id, request)
          break
        }
        case 'shelf': {
          const request = { rackId: parent, shelfCode: normalizedCode }
          if (id === undefined) await warehouseApi.createShelf(request)
          else await warehouseApi.updateShelf(id, request)
          break
        }
        case 'bin': {
          const request = { shelfId: parent, binCode: normalizedCode, capacity: parsedCapacity, isActive }
          if (id === undefined) await warehouseApi.createBin(request)
          else await warehouseApi.updateBin(id, request)
          break
        }
      }
      onSaved()
    } catch (saveError) {
      setError(getErrorMessage(saveError))
      if (saveError instanceof ApiError) {
        setValidationMessages(Object.values(saveError.validationErrors).flat())
      }
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal
      description={`Chọn ${definition.parentLabel.toLocaleLowerCase('vi')} từ cấu trúc hiện có.`}
      onClose={onClose}
      title={location ? `Cập nhật ${definition.singular}` : `Thêm ${definition.singular}`}
    >
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        <ValidationSummary messages={validationMessages} />
        <label className="form-field">
          <span>{definition.parentLabel} <b>*</b></span>
          <select onChange={(event) => setParentId(event.target.value)} required value={parentId}>
            <option value="">Chọn {definition.parentLabel.toLocaleLowerCase('vi')}</option>
            {parentOptions.map((option) => (
              <option key={option.id} value={option.id}>{option.label}</option>
            ))}
          </select>
        </label>
        <label className="form-field">
          <span>{definition.codeLabel} <b>*</b></span>
          <input
            autoFocus
            maxLength={definition.codeMaxLength}
            onChange={(event) => setCode(event.target.value)}
            required
            value={code}
          />
        </label>
        {kind === 'zone' ? (
          <label className="form-field">
            <span>Tên khu vực <b>*</b></span>
            <input maxLength={definition.nameMaxLength} onChange={(event) => setName(event.target.value)} required value={name} />
          </label>
        ) : null}
        {kind === 'bin' ? (
          <>
            <label className="form-field">
              <span>Sức chứa</span>
              <input min="0.001" onChange={(event) => setCapacity(event.target.value)} step="0.001" type="number" value={capacity} />
              <small>Để trống nếu schema không khai báo giới hạn sức chứa.</small>
            </label>
            <label className="checkbox-field">
              <input checked={isActive} onChange={(event) => setIsActive(event.target.checked)} type="checkbox" />
              <span>Đang hoạt động</span>
            </label>
          </>
        ) : null}
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Hủy</button>
          <button className="btn btn-primary" disabled={saving || parentOptions.length === 0} type="submit">
            {saving ? 'Đang lưu…' : 'Lưu vị trí'}
          </button>
        </div>
      </form>
    </Modal>
  )
}

function filterStructure(zones: WarehouseZoneNodeResponse[], rawSearch: string): WarehouseZoneNodeResponse[] {
  const search = rawSearch.trim().toLocaleLowerCase('vi')
  if (!search) return zones

  const matches = (...values: (string | undefined)[]) =>
    values.some((value) => value?.toLocaleLowerCase('vi').includes(search))

  return zones.flatMap((zone) => {
    const zoneMatches = matches(zone.zoneCode, zone.zoneName)
    const aisles = zone.aisles.flatMap((aisle) => {
      const aisleMatches = matches(aisle.aisleCode)
      const racks = aisle.racks.flatMap((rack) => {
        const rackMatches = matches(rack.rackCode)
        const shelves = rack.shelves.flatMap((shelf) => {
          const shelfMatches = matches(shelf.shelfCode)
          const bins = shelf.bins.filter((bin) => matches(bin.binCode))
          if (zoneMatches || aisleMatches || rackMatches || shelfMatches || bins.length > 0) {
            return [shelfMatches || rackMatches || aisleMatches || zoneMatches ? shelf : { ...shelf, bins }]
          }
          return []
        })
        if (rackMatches || aisleMatches || zoneMatches || shelves.length > 0) {
          return [rackMatches || aisleMatches || zoneMatches ? rack : { ...rack, shelves }]
        }
        return []
      })
      if (aisleMatches || zoneMatches || racks.length > 0) {
        return [aisleMatches || zoneMatches ? aisle : { ...aisle, racks }]
      }
      return []
    })
    if (zoneMatches || aisles.length > 0) return [zoneMatches ? zone : { ...zone, aisles }]
    return []
  })
}

function getWarehouseLocationRows(structure: WarehouseStructureResponse): WarehouseLocationRow[] {
  const rows: WarehouseLocationRow[] = []
  const warehouseLabel = `${structure.warehouse.warehouseCode} — ${structure.warehouse.warehouseName}`

  structure.zones.forEach((zone) => {
    rows.push({ item: mapZone(zone, structure.warehouse.warehouseId), depth: 0, parentLabel: warehouseLabel })
    zone.aisles.forEach((aisle) => {
      rows.push({ item: mapAisle(aisle, zone.zoneId), depth: 1, parentLabel: zone.zoneCode })
      aisle.racks.forEach((rack) => {
        rows.push({ item: mapRack(rack, aisle.aisleId), depth: 2, parentLabel: aisle.aisleCode })
        rack.shelves.forEach((shelf) => {
          rows.push({ item: mapShelf(shelf, rack.rackId), depth: 3, parentLabel: rack.rackCode })
          shelf.bins.forEach((bin) => {
            rows.push({ item: mapBin(bin), depth: 4, parentLabel: shelf.shelfCode })
          })
        })
      })
    })
  })

  return rows
}

function WarehouseTree({
  structure,
  onAdd,
  onEdit,
  onDelete,
  onView,
  searchQuery,
  hasUnfilteredZones,
  onClearSearch,
}: {
  structure: WarehouseStructureResponse
  onAdd: (kind: LocationKind, parentId: number) => void
  onEdit: (item: LocationItem) => void
  onDelete: (item: LocationItem) => void
  onView: (item: LocationItem) => void
  searchQuery: string
  hasUnfilteredZones: boolean
  onClearSearch: () => void
}) {
  const rows = getWarehouseLocationRows(structure)

  return (
    <div className="warehouse-location-grid">
      {rows.length > 0 ? (
        <div className="warehouse-location-table-scroll">
          <table className="warehouse-location-table">
            <thead>
              <tr>
                <th scope="col">Cấp và mã vị trí</th>
                <th scope="col">Thuộc cấp</th>
                <th scope="col">Sức chứa</th>
                <th scope="col">Trạng thái</th>
                <th scope="col">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(({ item, depth, parentLabel }) => {
                const childKind = item.kind === 'zone'
                  ? 'aisle'
                  : item.kind === 'aisle'
                    ? 'rack'
                    : item.kind === 'rack'
                      ? 'shelf'
                      : item.kind === 'shelf'
                        ? 'bin'
                        : null
                return (
                  <tr data-kind={item.kind} key={`${item.kind}-${item.id}`}>
                    <td>
                      <div className="warehouse-location-identity" style={{ paddingInlineStart: `${depth * 21}px` }}>
                        <span className="warehouse-location-level">{locationDefinitions[item.kind].label}</span>
                        <div>
                          <strong>{item.code}</strong>
                          {item.name ? <small>{item.name}</small> : null}
                        </div>
                      </div>
                    </td>
                    <td><span className="warehouse-location-parent">{parentLabel}</span></td>
                    <td>
                      {item.kind === 'bin'
                        ? item.capacity === null || item.capacity === undefined ? '—' : item.capacity
                        : '—'}
                    </td>
                    <td>
                      {item.kind === 'bin' ? (
                        <span className={`warehouse-location-status ${item.isActive ? 'is-active' : 'is-inactive'}`}>
                          {item.isActive ? 'Đang hoạt động' : 'Ngừng hoạt động'}
                        </span>
                      ) : <span className="warehouse-location-not-applicable">—</span>}
                    </td>
                    <td>
                      <div className="warehouse-location-actions">
                        {childKind ? (
                          <button
                            aria-label={`Thêm ${locationDefinitions[childKind].singular} trong ${item.code}`}
                            className="btn btn-small btn-secondary"
                            onClick={() => onAdd(childKind, item.id)}
                            type="button"
                          >
                            + {locationDefinitions[childKind].label}
                          </button>
                        ) : null}
                        <button
                          aria-label={`Xem ${locationDefinitions[item.kind].singular} ${item.code}`}
                          className="btn btn-small btn-secondary"
                          onClick={() => onView(item)}
                          type="button"
                        >
                          Chi tiết
                        </button>
                        <button
                          aria-label={`Sửa ${locationDefinitions[item.kind].singular} ${item.code}`}
                          className="btn btn-small btn-secondary"
                          onClick={() => onEdit(item)}
                          type="button"
                        >
                          Sửa
                        </button>
                        <button
                          aria-label={`Xóa ${locationDefinitions[item.kind].singular} ${item.code}`}
                          className="btn btn-small btn-danger-ghost"
                          onClick={() => onDelete(item)}
                          type="button"
                        >
                          Xóa
                        </button>
                      </div>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      ) : (
        <div className="warehouse-location-empty">
          <span aria-hidden="true" className="warehouse-location-empty-mark">{hasUnfilteredZones ? '⌕' : '01'}</span>
          <div>
            <strong>{hasUnfilteredZones ? 'Không tìm thấy vị trí phù hợp' : 'Kho chưa có khu vực lưu trữ'}</strong>
            <p>
              {hasUnfilteredZones
                ? `Không có kết quả cho “${searchQuery.trim()}”. Hãy thử mã khác hoặc xóa bộ lọc.`
                : 'Tạo khu vực đầu tiên để bắt đầu xây dựng cấu trúc kho.'}
            </p>
          </div>
          {hasUnfilteredZones ? (
            <button className="btn btn-small btn-secondary" onClick={onClearSearch} type="button">
              Xóa tìm kiếm
            </button>
          ) : (
            <button
              className="btn btn-small btn-primary"
              onClick={() => onAdd('zone', structure.warehouse.warehouseId)}
              type="button"
            >
              + Thêm khu vực
            </button>
          )}
        </div>
      )}
    </div>
  )
}

function WarehouseDetails({ warehouse, children }: { warehouse: WarehouseResponse; children: ReactNode }) {
  return (
    <header className="warehouse-selected-header">
      <div className="warehouse-selected-identity">
        <span className="warehouse-selected-code">{warehouse.warehouseCode}</span>
        <h2 id="warehouse-detail-title">{warehouse.warehouseName}</h2>
        <p>{warehouse.address}</p>
      </div>
      <div className="warehouse-selected-meta">
        <span className={`warehouse-type-badge warehouse-type-${warehouse.warehouseType.toLocaleLowerCase()}`}>
          {warehouseTypeLabel(warehouse.warehouseType)}
        </span>
        <StatusBadge active={warehouse.isActive} />
      </div>
      <div className="warehouse-selected-actions">{children}</div>
    </header>
  )
}

function WarehousesPage() {
  const warehousesQuery = useApiQuery<WarehouseResponse[]>(warehouseRoutes.warehouses)
  const [selectedWarehouseId, setSelectedWarehouseId] = useState<number | null>(null)
  const [workspaceView, setWorkspaceView] = useState<'list' | 'detail'>('list')
  const [detailTab, setDetailTab] = useState<'locations' | 'overview'>('locations')
  const structureQuery = useApiQuery<WarehouseStructureResponse>(
    selectedWarehouseId === null ? null : warehouseRoutes.structure(selectedWarehouseId),
  )
  const [search, setSearch] = useState('')
  const [statusFilter, setStatusFilter] = useState('all')
  const [warehousePage, setWarehousePage] = useState(1)
  const [locationSearch, setLocationSearch] = useState('')
  const [warehouseDialog, setWarehouseDialog] = useState<WarehouseResponse | null | undefined>(undefined)
  const [locationDialog, setLocationDialog] = useState<{
    kind: LocationKind
    location: LocationItem | null
    parentId: number
  } | null>(null)
  const [detailLocation, setDetailLocation] = useState<LocationItem | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const warehouses = warehousesQuery.data ?? EMPTY_WAREHOUSES

  const filteredWarehouses = useMemo(() => {
    const normalized = search.trim().toLocaleLowerCase('vi')
    return warehouses.filter((warehouse) => {
      const matchesSearch =
        normalized.length === 0
        || warehouse.warehouseCode.toLocaleLowerCase('vi').includes(normalized)
        || warehouse.warehouseName.toLocaleLowerCase('vi').includes(normalized)
        || warehouse.address.toLocaleLowerCase('vi').includes(normalized)
      const matchesStatus =
        statusFilter === 'all'
        || (statusFilter === 'active' ? warehouse.isActive : !warehouse.isActive)
      return matchesSearch && matchesStatus
    })
  }, [warehouses, search, statusFilter])
  const warehousePageSize = 10
  const warehousePageCount = Math.max(1, Math.ceil(filteredWarehouses.length / warehousePageSize))
  const currentWarehousePage = Math.min(warehousePage, warehousePageCount)
  const visibleWarehouses = filteredWarehouses.slice(
    (currentWarehousePage - 1) * warehousePageSize,
    currentWarehousePage * warehousePageSize,
  )
  const activeWarehouseCount = warehouses.filter((warehouse) => warehouse.isActive).length
  const centralWarehouseCount = warehouses.filter((warehouse) => warehouse.warehouseType === 'Central').length
  const branchWarehouseCount = warehouses.filter((warehouse) => warehouse.warehouseType === 'Branch').length

  const structure = structureQuery.data
  const displayedZones = structure ? filterStructure(structure.zones, locationSearch) : []
  const displayedStructure = structure ? { ...structure, zones: displayedZones } : null
  const selectedWarehouse = structure?.warehouse
    ?? warehouses.find((warehouse) => warehouse.warehouseId === selectedWarehouseId)

  const parentOptions = useMemo(() => {
    if (!locationDialog) return []
    const activeStructure = structureQuery.data
    switch (locationDialog.kind) {
      case 'zone':
        return warehouses.map((warehouse) => ({
          id: warehouse.warehouseId,
          label: `${warehouse.warehouseCode} — ${warehouse.warehouseName}`,
        }))
      case 'aisle':
        return (activeStructure?.zones ?? []).map((zone) => ({
          id: zone.zoneId,
          label: `${zone.zoneCode} — ${zone.zoneName}`,
        }))
      case 'rack':
        return (activeStructure?.zones ?? []).flatMap((zone) =>
          zone.aisles.map((aisle) => ({
            id: aisle.aisleId,
            label: `${zone.zoneCode} / ${aisle.aisleCode}`,
          })),
        )
      case 'shelf':
        return (activeStructure?.zones ?? []).flatMap((zone) =>
          zone.aisles.flatMap((aisle) =>
            aisle.racks.map((rack) => ({
              id: rack.rackId,
              label: `${zone.zoneCode} / ${aisle.aisleCode} / ${rack.rackCode}`,
            })),
          ),
        )
      case 'bin':
        return (activeStructure?.zones ?? []).flatMap((zone) =>
          zone.aisles.flatMap((aisle) =>
            aisle.racks.flatMap((rack) =>
              rack.shelves.map((shelf) => ({
                id: shelf.shelfId,
                label: `${zone.zoneCode} / ${aisle.aisleCode} / ${rack.rackCode} / ${shelf.shelfCode}`,
              })),
            ),
          ),
        )
    }
  }, [locationDialog, structureQuery.data, warehouses])

  function refreshStructure() {
    structureQuery.reload()
  }

  function openWarehouseDetails(warehouseId: number) {
    setSelectedWarehouseId(warehouseId)
    setWorkspaceView('detail')
    setDetailTab('locations')
  }

  function saveWarehouse(warehouse: WarehouseResponse) {
    const isNew = warehouseDialog === null
    setWarehouseDialog(undefined)
    setSelectedWarehouseId(warehouse.warehouseId)
    setWorkspaceView('detail')
    setDetailTab('locations')
    setNotice(isNew ? 'Đã thêm kho hàng.' : 'Đã cập nhật kho hàng.')
    setActionError(null)
    warehousesQuery.reload()
    if (selectedWarehouseId === warehouse.warehouseId) structureQuery.reload()
  }

  async function deleteWarehouse(warehouse: WarehouseResponse) {
    if (!window.confirm(`Xóa kho "${warehouse.warehouseName}"?`)) return
    setActionError(null)
    setNotice(null)
    try {
      await warehouseApi.deleteWarehouse(warehouse.warehouseId)
      if (selectedWarehouseId === warehouse.warehouseId) {
        setSelectedWarehouseId(null)
        setWorkspaceView('list')
      }
      setNotice('Đã xóa kho hàng.')
      warehousesQuery.reload()
    } catch (error) {
      setActionError(getErrorMessage(error))
    }
  }

  function saveLocation() {
    const kind = locationDialog?.kind
    setLocationDialog(null)
    setActionError(null)
    setNotice(kind ? `Đã lưu ${locationDefinitions[kind].singular}.` : 'Đã lưu cấu trúc kho.')
    refreshStructure()
  }

  async function deleteLocation(location: LocationItem) {
    if (!window.confirm(`Xóa ${locationDefinitions[location.kind].singular} "${location.code}"?`)) return
    setActionError(null)
    setNotice(null)
    try {
      switch (location.kind) {
        case 'zone':
          await warehouseApi.deleteZone(location.id)
          break
        case 'aisle':
          await warehouseApi.deleteAisle(location.id)
          break
        case 'rack':
          await warehouseApi.deleteRack(location.id)
          break
        case 'shelf':
          await warehouseApi.deleteShelf(location.id)
          break
        case 'bin':
          await warehouseApi.deleteBin(location.id)
          break
      }
      setNotice(`Đã xóa ${locationDefinitions[location.kind].singular}.`)
      refreshStructure()
    } catch (error) {
      setActionError(getErrorMessage(error))
    }
  }

  function parentOptionsForEdit(kind: LocationKind, selectedParentId: number) {
    const currentOptions = parentOptions
    if (currentOptions.some((option) => option.id === selectedParentId)) return currentOptions

    const parentName = kind === 'zone'
      ? warehouses.find((warehouse) => warehouse.warehouseId === selectedParentId)?.warehouseName
      : undefined
    if (!parentName) return currentOptions
    return [...currentOptions, { id: selectedParentId, label: parentName }]
  }

  const warehouseColumns = [
    {
      key: 'code',
      title: 'Mã kho',
      render: (warehouse: WarehouseResponse) => (
        <span className="warehouse-table-code">{warehouse.warehouseCode}</span>
      ),
    },
    {
      key: 'name',
      title: 'Tên kho',
      render: (warehouse: WarehouseResponse) => (
        <div className="warehouse-table-name">
          <strong>{warehouse.warehouseName}</strong>
          <small>{warehouse.parentWarehouseId === null ? 'Không có kho cha' : `Kho cha #${warehouse.parentWarehouseId}`}</small>
        </div>
      ),
    },
    {
      key: 'type',
      title: 'Loại kho',
      render: (warehouse: WarehouseResponse) => (
        <span className={`warehouse-type-badge warehouse-type-${warehouse.warehouseType.toLocaleLowerCase()}`}>
          {warehouseTypeLabel(warehouse.warehouseType)}
        </span>
      ),
    },
    {
      key: 'address',
      title: 'Địa chỉ',
      render: (warehouse: WarehouseResponse) => (
        <span className="warehouse-table-address">{warehouse.address}</span>
      ),
    },
    {
      key: 'status',
      title: 'Trạng thái',
      render: (warehouse: WarehouseResponse) => <StatusBadge active={warehouse.isActive} />,
    },
    {
      key: 'actions',
      title: 'Thao tác',
      align: 'right' as const,
      render: (warehouse: WarehouseResponse) => (
        <div className="warehouse-table-actions">
          <button
            aria-label={`Xem cấu trúc kho ${warehouse.warehouseName}`}
            className="btn btn-small btn-primary"
            onClick={() => openWarehouseDetails(warehouse.warehouseId)}
            type="button"
          >
            Cấu trúc
          </button>
          <button
            aria-label={`Sửa kho ${warehouse.warehouseName}`}
            className="btn btn-small btn-secondary"
            onClick={() => setWarehouseDialog(warehouse)}
            type="button"
          >
            Sửa
          </button>
          <button
            aria-label={`Xóa kho ${warehouse.warehouseName}`}
            className="btn btn-small btn-danger-ghost"
            onClick={() => void deleteWarehouse(warehouse)}
            type="button"
          >
            Xóa
          </button>
        </div>
      ),
    },
  ]

  return (
    <div className="wms-page warehouses-page">
      <PageHeading
        action={
          <button className="btn btn-primary" onClick={() => setWarehouseDialog(null)} type="button">
            <span className="button-plus">+</span> Thêm kho
          </button>
        }
        description="Quản lý danh mục kho, trạng thái hoạt động và cấu trúc vị trí lưu trữ."
        eyebrow="Quản lý kho"
        title="Kho hàng và vị trí"
      />
      <section aria-label="Tổng quan mạng lưới kho" className="warehouse-summary-strip">
        <div className="warehouse-summary-heading">
          <span className="warehouse-summary-mark" aria-hidden="true">WH</span>
          <div>
            <span className="warehouse-section-kicker">MẠNG LƯỚI KHO</span>
            <strong>Số liệu trong phạm vi truy cập</strong>
          </div>
        </div>
        <div className="warehouse-summary-metrics">
          <div className="warehouse-summary-item" data-tone="blue">
            <strong>{warehousesQuery.loading ? '…' : warehousesQuery.error ? '—' : warehouses.length}</strong>
            <span>Tổng kho</span>
          </div>
          <div className="warehouse-summary-item" data-tone="green">
            <strong>{warehousesQuery.loading ? '…' : warehousesQuery.error ? '—' : activeWarehouseCount}</strong>
            <span>Đang hoạt động</span>
          </div>
          <div className="warehouse-summary-item" data-tone="violet">
            <strong>{warehousesQuery.loading ? '…' : warehousesQuery.error ? '—' : centralWarehouseCount}</strong>
            <span>Kho trung tâm</span>
          </div>
          <div className="warehouse-summary-item" data-tone="amber">
            <strong>{warehousesQuery.loading ? '…' : warehousesQuery.error ? '—' : branchWarehouseCount}</strong>
            <span>Kho chi nhánh</span>
          </div>
        </div>
      </section>
      <nav aria-label="Khu vực quản lý kho" className="warehouse-workspace-tabs">
        <button
          aria-pressed={workspaceView === 'list'}
          className={workspaceView === 'list' ? 'is-active' : ''}
          onClick={() => setWorkspaceView('list')}
          type="button"
        >
          <span className="warehouse-tab-index">01</span>
          <span>Danh sách kho</span>
          <span className="warehouse-tab-count">{warehousesQuery.loading ? '…' : warehouses.length}</span>
        </button>
        <button
          aria-pressed={workspaceView === 'detail'}
          className={workspaceView === 'detail' ? 'is-active' : ''}
          disabled={!selectedWarehouse}
          onClick={() => setWorkspaceView('detail')}
          type="button"
        >
          <span className="warehouse-tab-index">02</span>
          <span>Chi tiết &amp; vị trí</span>
          {selectedWarehouse ? <span className="warehouse-tab-context">{selectedWarehouse.warehouseCode}</span> : null}
        </button>
      </nav>
      {notice ? <NoticeBanner message={notice} onDismiss={() => setNotice(null)} /> : null}
      {actionError ? <ErrorBanner message={actionError} /> : null}
      {warehousesQuery.error ? <ErrorBanner message={warehousesQuery.error} onRetry={warehousesQuery.reload} /> : null}
      {workspaceView === 'list' ? (
        <section aria-labelledby="warehouse-list-title" className="panel warehouse-registry">
          <div className="warehouse-registry-heading">
            <div>
              <span className="warehouse-section-kicker">DANH MỤC VẬN HÀNH</span>
              <h2 id="warehouse-list-title">Danh sách kho</h2>
            </div>
            <span className="warehouse-result-count">
              {warehousesQuery.loading ? 'Đang tải' : `${filteredWarehouses.length} kho`}
            </span>
          </div>
          <div className="warehouse-registry-toolbar">
            <div className="warehouse-search-filter">
              <label className="search-box">
                <span aria-hidden="true">⌕</span>
                <input
                  aria-label="Tìm kho"
                  onChange={(event) => {
                    setSearch(event.target.value)
                    setWarehousePage(1)
                  }}
                  placeholder="Tìm mã kho, tên hoặc địa chỉ..."
                  value={search}
                />
              </label>
              <label className="warehouse-status-filter">
                <span>Trạng thái</span>
                <select
                  aria-label="Lọc trạng thái kho"
                  onChange={(event) => {
                    setStatusFilter(event.target.value)
                    setWarehousePage(1)
                  }}
                  value={statusFilter}
                >
                  <option value="all">Tất cả</option>
                  <option value="active">Đang hoạt động</option>
                  <option value="inactive">Ngừng hoạt động</option>
                </select>
              </label>
            </div>
            <span className="warehouse-table-caption">Dữ liệu kho theo phạm vi được cấp</span>
          </div>
          <div className="warehouse-table-frame">
            <DataTable
              columns={warehouseColumns}
              emptyMessage={warehouses.length === 0
                ? 'Chưa có kho trong phạm vi dữ liệu hiện tại.'
                : 'Không tìm thấy kho phù hợp với tiêu chí tìm kiếm.'}
              getKey={(warehouse) => warehouse.warehouseId}
              loading={warehousesQuery.loading}
              rows={visibleWarehouses}
            />
          </div>
          {!warehousesQuery.loading && filteredWarehouses.length > warehousePageSize ? (
            <div className="warehouse-table-pagination">
              <span>
                Hiển thị {(currentWarehousePage - 1) * warehousePageSize + 1}–
                {Math.min(currentWarehousePage * warehousePageSize, filteredWarehouses.length)} trong {filteredWarehouses.length} kho
              </span>
              <div>
                <button
                  className="btn btn-small btn-secondary"
                  disabled={currentWarehousePage <= 1}
                  onClick={() => setWarehousePage((current) => current - 1)}
                  type="button"
                >
                  Trước
                </button>
                <span>Trang {currentWarehousePage} / {warehousePageCount}</span>
                <button
                  className="btn btn-small btn-secondary"
                  disabled={currentWarehousePage >= warehousePageCount}
                  onClick={() => setWarehousePage((current) => current + 1)}
                  type="button"
                >
                  Sau
                </button>
              </div>
            </div>
          ) : null}
        </section>
      ) : selectedWarehouse ? (
        <section aria-labelledby="warehouse-detail-title" className="panel warehouse-detail-workspace">
          <div className="warehouse-detail-breadcrumb">
            <button className="warehouse-back-button" onClick={() => setWorkspaceView('list')} type="button">
              <span aria-hidden="true">←</span> Danh sách kho
            </button>
            <span aria-hidden="true">/</span>
            <span>{selectedWarehouse.warehouseCode}</span>
          </div>
          <WarehouseDetails warehouse={selectedWarehouse}>
            <button
              className="btn btn-small btn-secondary"
              onClick={() => setWarehouseDialog(selectedWarehouse)}
              type="button"
            >
              Sửa kho
            </button>
            <button
              className="btn btn-small btn-primary"
              onClick={() => setLocationDialog({
                kind: 'zone',
                location: null,
                parentId: selectedWarehouse.warehouseId,
              })}
              type="button"
            >
              + Thêm khu vực
            </button>
          </WarehouseDetails>
          <nav aria-label="Thông tin kho và vị trí" className="warehouse-detail-tabs">
            <button
              aria-pressed={detailTab === 'locations'}
              className={detailTab === 'locations' ? 'is-active' : ''}
              onClick={() => setDetailTab('locations')}
              type="button"
            >
              Cấu trúc vị trí
              {structure ? <span>{getWarehouseLocationRows(structure).length} mục</span> : null}
            </button>
            <button
              aria-pressed={detailTab === 'overview'}
              className={detailTab === 'overview' ? 'is-active' : ''}
              onClick={() => setDetailTab('overview')}
              type="button"
            >
              Thông tin kho
            </button>
          </nav>
          {structureQuery.error ? (
            <ErrorBanner message={structureQuery.error} onRetry={structureQuery.reload} />
          ) : null}
          {detailTab === 'overview' ? (
            <dl className="warehouse-facts-grid">
              <div><dt>Mã kho</dt><dd>{selectedWarehouse.warehouseCode}</dd></div>
              <div><dt>Tên kho</dt><dd>{selectedWarehouse.warehouseName}</dd></div>
              <div><dt>Loại kho</dt><dd>{warehouseTypeLabel(selectedWarehouse.warehouseType)}</dd></div>
              <div><dt>Trạng thái</dt><dd><StatusBadge active={selectedWarehouse.isActive} /></dd></div>
              <div><dt>Địa chỉ</dt><dd>{selectedWarehouse.address}</dd></div>
              <div><dt>ID kho cha</dt><dd>{selectedWarehouse.parentWarehouseId ?? '—'}</dd></div>
            </dl>
          ) : (
            <>
              <div className="warehouse-location-toolbar">
                <div>
                  <span className="warehouse-section-kicker">SƠ ĐỒ LƯU TRỮ</span>
                  <strong>Kho <b>›</b> Khu vực <b>›</b> Dãy <b>›</b> Kệ <b>›</b> Kệ con <b>›</b> Vị trí</strong>
                </div>
                <label className="search-box">
                  <span aria-hidden="true">⌕</span>
                  <input
                    aria-label="Tìm vị trí trong cấu trúc"
                    onChange={(event) => setLocationSearch(event.target.value)}
                    placeholder="Tìm mã khu vực, dãy, kệ..."
                    value={locationSearch}
                  />
                </label>
              </div>
              {structureQuery.loading ? (
                <div className="warehouse-location-loading">
                  <span className="spinner" aria-hidden="true" /> Đang tải cấu trúc kho...
                </div>
              ) : displayedStructure ? (
                <WarehouseTree
                  hasUnfilteredZones={(structure?.zones.length ?? 0) > 0}
                  onAdd={(kind, parentId) => setLocationDialog({ kind, location: null, parentId })}
                  onClearSearch={() => setLocationSearch('')}
                  onDelete={(item) => void deleteLocation(item)}
                  onEdit={(item) => setLocationDialog({ kind: item.kind, location: item, parentId: item.parentId })}
                  onView={setDetailLocation}
                  searchQuery={locationSearch}
                  structure={displayedStructure}
                />
              ) : null}
            </>
          )}
        </section>
      ) : (
        <section aria-live="polite" className="warehouse-detail-empty">
          <span aria-hidden="true">02</span>
          <strong>Chọn một kho để mở chi tiết</strong>
          <p>Chọn “Cấu trúc” ở dòng kho cần xem để quản lý thông tin và vị trí lưu trữ.</p>
        </section>
      )}

      {warehouseDialog !== undefined ? (
        <WarehouseDialog
          key={warehouseDialog?.warehouseId ?? 'new'}
          onClose={() => setWarehouseDialog(undefined)}
          onSaved={saveWarehouse}
          warehouse={warehouseDialog}
        />
      ) : null}
      {locationDialog ? (
        <LocationDialog
          initialParentId={locationDialog.parentId}
          key={`${locationDialog.kind}-${locationDialog.location?.id ?? 'new'}`}
          kind={locationDialog.kind}
          location={locationDialog.location}
          onClose={() => setLocationDialog(null)}
          onSaved={saveLocation}
          parentOptions={parentOptionsForEdit(
            locationDialog.kind,
            locationDialog.location?.parentId ?? locationDialog.parentId,
          )}
        />
      ) : null}
      {detailLocation ? (
        <Modal
          description="Chi tiết vị trí từ cấu trúc kho backend."
          onClose={() => setDetailLocation(null)}
          title={`Chi tiết ${locationDefinitions[detailLocation.kind].singular}`}
        >
          <dl className="detail-list">
            <div><dt>Cấp</dt><dd>{locationDefinitions[detailLocation.kind].label}</dd></div>
            <div><dt>ID</dt><dd>{detailLocation.id}</dd></div>
            <div><dt>Mã</dt><dd>{detailLocation.code}</dd></div>
            {detailLocation.name ? <div><dt>Tên</dt><dd>{detailLocation.name}</dd></div> : null}
            <div><dt>ID cấp cha</dt><dd>{detailLocation.parentId}</dd></div>
            {detailLocation.kind === 'bin' ? (
              <>
                <div><dt>Sức chứa</dt><dd>{detailLocation.capacity ?? '—'}</dd></div>
                <div><dt>Trạng thái</dt><dd>{detailLocation.isActive ? 'Đang hoạt động' : 'Ngừng hoạt động'}</dd></div>
              </>
            ) : null}
          </dl>
        </Modal>
      ) : null}
    </div>
  )
}

export default WarehousesPage
