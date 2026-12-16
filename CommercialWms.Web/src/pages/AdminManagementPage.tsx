import { useState } from 'react'
import type { FormEvent } from 'react'
import { ErrorBanner, PageHeading, ResourceOverview } from '../components/Ui'
import { apiClient, getErrorMessage } from '../services/apiClient'
import { useApiQuery } from '../hooks/useApiQuery'
import type { AuthenticatedUserResponse } from './LoginPage'
import type { WarehouseResponse } from '../types/contracts'

interface EmployeeResponse {
  employeeId: number
  employeeCode: string
  fullName: string
  email: string | null
  phone: string | null
  jobTitle: string | null
  isActive: boolean
}

interface AdminUserResponse {
  userId: number
  userName: string
  employeeId: number | null
  employeeCode: string | null
  employeeName: string | null
  systemRoles: string[]
  isActive: boolean
}

interface AdminUserRoleOption {
  name: string
  description: string
  assignable: boolean
}

interface AdminAuditLog {
  auditLogId: number
  employeeId: number | null
  actionName: string
  entityName: string
  entityId: string | null
  oldValues: string | null
  newValues: string | null
  createdAt: string
}

interface WarehouseAssignmentResponse {
  warehouseEmployeeId: number
  warehouseId: number
  employeeId: number
  employeeCode: string
  employeeName: string
  assignmentRole: string
  assignedFrom: string
  assignedTo: string | null
}

interface AdminManagementPageProps {
  user: AuthenticatedUserResponse
}

const today = new Date().toISOString().slice(0, 10)

function AdminManagementPage({ user }: AdminManagementPageProps) {
  const [selectedWarehouseId, setSelectedWarehouseId] = useState<number | null>(null)
  const [saving, setSaving] = useState(false)
  const [mutationError, setMutationError] = useState<string | null>(null)
  const [employeeCode, setEmployeeCode] = useState('')
  const [employeeName, setEmployeeName] = useState('')
  const [employeeEmail, setEmployeeEmail] = useState('')
  const [employeePhone, setEmployeePhone] = useState('')
  const [newAccountEmployeeId, setNewAccountEmployeeId] = useState('')
  const [newAccountName, setNewAccountName] = useState('')
  const [newAccountPassword, setNewAccountPassword] = useState('')
  const [newAccountRole, setNewAccountRole] = useState('')
  const [roleDrafts, setRoleDrafts] = useState<Record<number, string[]>>({})
  const [assignmentEmployeeId, setAssignmentEmployeeId] = useState('')
  const [assignmentRole, setAssignmentRole] = useState('Staff')

  const warehousesQuery = useApiQuery<WarehouseResponse[]>('/api/Warehouses')
  const employeesQuery = useApiQuery<EmployeeResponse[]>('/api/admin/employees')
  const accountsQuery = useApiQuery<AdminUserResponse[]>('/api/admin/users')
  const rolesQuery = useApiQuery<AdminUserRoleOption[]>('/api/admin/users/roles')
  const auditLogsQuery = useApiQuery<AdminAuditLog[]>('/api/admin/audit-logs')
  const warehouses = warehousesQuery.data ?? []
  const employees = employeesQuery.data ?? []
  const accounts = accountsQuery.data ?? []
  const roles = rolesQuery.data ?? []
  const auditLogs = auditLogsQuery.data ?? []
  const effectiveWarehouseId = selectedWarehouseId ?? warehouses[0]?.warehouseId ?? null
  const assignmentsQuery = useApiQuery<WarehouseAssignmentResponse[]>(
    effectiveWarehouseId === null
      ? null
      : `/api/admin/warehouses/${effectiveWarehouseId}/assignments`,
  )
  const assignments = assignmentsQuery.data ?? []
  const loading = warehousesQuery.loading
    || employeesQuery.loading
    || accountsQuery.loading
    || rolesQuery.loading
    || auditLogsQuery.loading
  const error =
    mutationError
    ?? warehousesQuery.error
    ?? employeesQuery.error
    ?? accountsQuery.error
    ?? rolesQuery.error
    ?? auditLogsQuery.error
    ?? assignmentsQuery.error

  const accountEmployeeIds = new Set(
    accounts.flatMap((account) => account.employeeId === null ? [] : [account.employeeId]),
  )

  function reloadAll() {
    setMutationError(null)
    warehousesQuery.reload()
    employeesQuery.reload()
    accountsQuery.reload()
    rolesQuery.reload()
    auditLogsQuery.reload()
  }

  async function perform(action: () => Promise<unknown>): Promise<boolean> {
    setSaving(true)
    setMutationError(null)
    try {
      await action()
      reloadAll()
      assignmentsQuery.reload()
      return true
    } catch (actionError) {
      setMutationError(getErrorMessage(actionError))
      return false
    } finally {
      setSaving(false)
    }
  }

  async function createEmployee(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const saved = await perform(() =>
      apiClient.post<EmployeeResponse>('/api/admin/employees', {
        employeeCode: employeeCode.trim(),
        fullName: employeeName.trim(),
        email: employeeEmail.trim() || null,
        phone: employeePhone.trim() || null,
        jobTitle: null,
      }),
    )
    if (!saved) return
    setEmployeeCode('')
    setEmployeeName('')
    setEmployeeEmail('')
    setEmployeePhone('')
  }

  async function createAccount(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!newAccountEmployeeId) return
    const saved = await perform(() =>
      apiClient.post<AdminUserResponse>('/api/admin/users', {
        employeeId: Number(newAccountEmployeeId),
        userName: newAccountName.trim(),
        password: newAccountPassword,
        systemRole: newAccountRole,
      }),
    )
    if (!saved) return
    setNewAccountEmployeeId('')
    setNewAccountName('')
    setNewAccountPassword('')
    setNewAccountRole('')
  }

  async function saveUserRoles(userId: number) {
    const saved = await perform(() =>
      apiClient.put(`/api/admin/users/${userId}/roles`, {
        systemRoles: roleDrafts[userId] ?? accounts.find((account) => account.userId === userId)?.systemRoles ?? [],
      }),
    )
    if (saved) {
      setRoleDrafts((current) => {
        const next = { ...current }
        delete next[userId]
        return next
      })
    }
  }

  async function saveHierarchy(
    warehouse: WarehouseResponse,
    warehouseType: WarehouseResponse['warehouseType'],
    parentWarehouseId: number | null,
  ) {
    await perform(() =>
      apiClient.put(`/api/admin/warehouses/${warehouse.warehouseId}/hierarchy`, {
        warehouseType,
        parentWarehouseId,
      }),
    )
  }

  async function createAssignment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (effectiveWarehouseId === null || !assignmentEmployeeId) return
    const saved = await perform(() =>
      apiClient.post(
        `/api/admin/warehouses/${effectiveWarehouseId}/assignments`,
        {
          employeeId: Number(assignmentEmployeeId),
          assignmentRole,
          assignedFrom: today,
        },
      ),
    )
    if (!saved) return
    setAssignmentEmployeeId('')
  }

  if (!user.roles.includes('SystemAdmin')) {
    return (
      <div className="wms-page admin-management-page">
        <PageHeading
          description="Chỉ danh tính SystemAdmin được phép truy cập khu vực quản trị ứng dụng."
          eyebrow="Quản trị ứng dụng"
          title="Không có quyền truy cập"
        />
        <section className="panel"><p>Quyền truy cập được kiểm soát ở Backend; tài khoản kho không thể mở khu vực này.</p></section>
      </div>
    )
  }

  const selectedWarehouse = warehouses.find(
    (warehouse) => warehouse.warehouseId === effectiveWarehouseId,
  )

  return (
    <div className="wms-page admin-management-page">
      <PageHeading
        description="Quản lý phân cấp kho, nhân viên được phân công và tài khoản đăng nhập."
        eyebrow="System Administrator"
        title="Quản trị ứng dụng"
      />
      <ResourceOverview
        description="Quản lý danh tính, phân công kho và rà soát hoạt động truy cập."
        icon="admin"
        metrics={[
          { label: 'Nhân viên', value: employeesQuery.loading ? '…' : employeesQuery.error ? '—' : `${employees.length}`, tone: 'blue' },
          { label: 'Phân công kho', value: assignmentsQuery.loading ? '…' : assignmentsQuery.error ? '—' : `${assignments.length}`, tone: 'teal' },
          { label: 'Sự kiện audit tải về', value: auditLogsQuery.loading ? '…' : auditLogsQuery.error ? '—' : `${auditLogs.length}`, tone: 'violet' },
          { label: 'Kho quản lý', value: warehousesQuery.loading ? '…' : warehousesQuery.error ? '—' : `${warehouses.length}`, tone: 'amber' },
        ]}
        title="Trung tâm quản trị"
      />
      {error ? <ErrorBanner message={error} onRetry={() => {
        reloadAll()
        assignmentsQuery.reload()
      }} /> : null}
      {loading ? <section className="panel">Đang tải dữ liệu quản trị...</section> : null}

      <section className="panel admin-section">
        <div className="admin-section-heading">
          <div><h2>Phân cấp kho</h2><p>Kho tổng duy nhất; kho con phải gắn với kho tổng.</p></div>
        </div>
        <div className="table-scroll">
          <table className="data-table">
            <thead><tr><th>Kho</th><th>Phân loại</th><th>Kho cha</th><th /></tr></thead>
            <tbody>
              {warehouses.map((warehouse) => (
                <WarehouseHierarchyRow
                  key={warehouse.warehouseId}
                  onSave={saveHierarchy}
                  saving={saving}
                  warehouse={warehouse}
                  warehouses={warehouses}
                />
              ))}
              {warehouses.length === 0 ? <tr><td className="table-message" colSpan={4}>Chưa có kho.</td></tr> : null}
            </tbody>
          </table>
        </div>
      </section>

      <section className="panel admin-section">
        <div className="admin-section-heading">
          <div><h2>Nhân viên</h2><p>Hồ sơ nhân viên dùng làm danh tính cho tài khoản và phân công kho.</p></div>
        </div>
        <form className="admin-inline-form" onSubmit={(event) => void createEmployee(event)}>
          <label className="form-field"><span>Mã nhân viên</span><input maxLength={30} onChange={(event) => setEmployeeCode(event.target.value)} required value={employeeCode} /></label>
          <label className="form-field"><span>Họ tên</span><input maxLength={150} onChange={(event) => setEmployeeName(event.target.value)} required value={employeeName} /></label>
          <label className="form-field"><span>Email</span><input maxLength={150} onChange={(event) => setEmployeeEmail(event.target.value)} type="email" value={employeeEmail} /></label>
          <label className="form-field"><span>Điện thoại</span><input maxLength={30} onChange={(event) => setEmployeePhone(event.target.value)} value={employeePhone} /></label>
          <button disabled={saving} type="submit">Thêm nhân viên</button>
        </form>
        <div className="table-scroll">
          <table className="data-table">
            <thead><tr><th>Mã</th><th>Họ tên</th><th>Email</th><th>Trạng thái</th><th /></tr></thead>
            <tbody>{employees.map((employee) => (
              <tr key={employee.employeeId}>
                <td>{employee.employeeCode}</td><td>{employee.fullName}</td>
                <td>{employee.email || '—'}</td><td>{employee.isActive ? 'Đang làm việc' : 'Đã ngừng'}</td>
                <td><button disabled={saving} onClick={() => void perform(() =>
                  apiClient.put(`/api/admin/employees/${employee.employeeId}`, {
                    fullName: employee.fullName,
                    email: employee.email,
                    phone: employee.phone,
                    jobTitle: employee.jobTitle,
                    isActive: !employee.isActive,
                  }),
                )} type="button">{employee.isActive ? 'Ngừng hoạt động' : 'Kích hoạt'}</button></td>
              </tr>
            ))}</tbody>
          </table>
        </div>
      </section>

      <section className="panel admin-section">
        <div className="admin-section-heading">
          <div><h2>Tài khoản và vai trò</h2><p>Mật khẩu được băm bởi ASP.NET Core Identity. SystemAdmin không thể được cấp từ giao diện.</p></div>
        </div>
        <form className="admin-inline-form" onSubmit={(event) => void createAccount(event)}>
          <label className="form-field"><span>Nhân viên</span>
            <select onChange={(event) => setNewAccountEmployeeId(event.target.value)} required value={newAccountEmployeeId}>
              <option value="">Chọn nhân viên</option>
              {employees.filter((employee) => employee.isActive && !accountEmployeeIds.has(employee.employeeId)).map((employee) => (
                <option key={employee.employeeId} value={employee.employeeId}>{employee.employeeCode} — {employee.fullName}</option>
              ))}
            </select>
          </label>
          <label className="form-field"><span>Tên đăng nhập</span><input maxLength={256} onChange={(event) => setNewAccountName(event.target.value)} required value={newAccountName} /></label>
          <label className="form-field"><span>Mật khẩu tạm thời</span><input minLength={12} onChange={(event) => setNewAccountPassword(event.target.value)} required type="password" value={newAccountPassword} /></label>
          <label className="form-field"><span>Vai trò hệ thống</span>
            <select onChange={(event) => setNewAccountRole(event.target.value)} value={newAccountRole}>
              <option value="">Không gán vai trò toàn cục</option>
              <option value="AreaManager">Quản lý khu vực</option>
              <option value="Accounting">Kế toán</option>
              <option value="VanCoTester">VanCoTester · Sản phẩm, Nhập, Xuất</option>
            </select>
          </label>
          <button disabled={saving} type="submit">Tạo tài khoản</button>
        </form>
        <div className="table-scroll">
          <table className="data-table">
            <thead><tr><th>Tài khoản</th><th>Nhân viên</th><th>Vai trò hệ thống</th><th>Trạng thái</th><th /></tr></thead>
            <tbody>{accounts.map((account) => (
              <tr key={account.userId}>
                <td>{account.userName}</td><td>{account.employeeId === null ? 'Không gắn nhân viên' : `${account.employeeCode} — ${account.employeeName}`}</td>
                <td>
                  {account.systemRoles.join(', ') || 'Theo phân công kho'}
                  <details className="admin-role-editor">
                    <summary>Quản lý vai trò</summary>
                    <div className="admin-role-options">
                      {roles.map((role) => {
                        const selected = (roleDrafts[account.userId] ?? account.systemRoles).includes(role.name)
                        const canChange = role.assignable || selected
                        return (
                          <label key={role.name}>
                            <input
                              checked={selected}
                              disabled={!canChange || account.userName.toLocaleLowerCase() === 'vancoadmin'}
                              onChange={(event) => setRoleDrafts((current) => {
                                const selectedRoles = current[account.userId] ?? account.systemRoles
                                const nextRoles = event.target.checked
                                  ? [...selectedRoles, role.name]
                                  : selectedRoles.filter((item) => item !== role.name)
                                return { ...current, [account.userId]: nextRoles }
                              })}
                              type="checkbox"
                            />
                            <span>{role.description}{!role.assignable ? ' · chỉ thu hồi được' : ''}</span>
                          </label>
                        )
                      })}
                      <button
                        disabled={saving || account.userName.toLocaleLowerCase() === 'vancoadmin'}
                        onClick={() => void saveUserRoles(account.userId)}
                        type="button"
                      >Lưu vai trò</button>
                    </div>
                  </details>
                </td>
                <td>{account.isActive ? 'Hoạt động' : 'Đã khóa'}</td>
                <td><button
                  disabled={saving || account.userName.toLocaleLowerCase() === 'vancoadmin'}
                  onClick={() => void perform(() =>
                    apiClient.put(`/api/admin/users/${account.userId}`, { isActive: !account.isActive }),
                  )}
                  type="button"
                >{account.isActive ? 'Khóa' : 'Mở khóa'}</button></td>
              </tr>
            ))}</tbody>
          </table>
        </div>
      </section>

      <section className="panel admin-section">
        <div className="admin-section-heading">
          <div><h2>Nhật ký hoạt động và đăng nhập</h2><p>Hiển thị tối đa 500 sự kiện mới nhất; actor nằm trong dữ liệu audit của sự kiện.</p></div>
        </div>
        <div className="table-scroll">
          <table className="data-table">
            <thead><tr><th>Thời điểm</th><th>Thao tác</th><th>Đối tượng</th><th>Actor / chi tiết</th></tr></thead>
            <tbody>{auditLogs.map((entry) => (
              <tr key={entry.auditLogId}>
                <td>{new Date(entry.createdAt).toLocaleString('vi-VN')}</td>
                <td>{entry.actionName}</td>
                <td>{entry.entityName}{entry.entityId ? ` · ${entry.entityId}` : ''}</td>
                <td><details><summary>Xem chi tiết</summary><pre>{[entry.oldValues, entry.newValues].filter(Boolean).join('\n')}</pre></details></td>
              </tr>
            ))}
              {auditLogs.length === 0 ? <tr><td className="table-message" colSpan={4}>Chưa có sự kiện audit.</td></tr> : null}
            </tbody>
          </table>
        </div>
      </section>

      <section className="panel admin-section">
        <div className="admin-section-heading">
          <div><h2>Phân công theo kho</h2><p>Quản lý, nhân viên và QC được gán theo phạm vi kho cụ thể.</p></div>
        </div>
        <label className="form-field admin-warehouse-select"><span>Kho</span>
          <select
            onChange={(event) => {
              setSelectedWarehouseId(event.target.value ? Number(event.target.value) : null)
            }}
            value={effectiveWarehouseId ?? ''}
          >
            {warehouses.map((warehouse) => <option key={warehouse.warehouseId} value={warehouse.warehouseId}>{warehouse.warehouseCode} — {warehouse.warehouseName}</option>)}
          </select>
        </label>
        {selectedWarehouse ? (
          <>
            <form className="admin-inline-form" onSubmit={(event) => void createAssignment(event)}>
              <label className="form-field"><span>Nhân viên</span>
                <select onChange={(event) => setAssignmentEmployeeId(event.target.value)} required value={assignmentEmployeeId}>
                  <option value="">Chọn nhân viên</option>
                  {employees.filter((employee) => employee.isActive).map((employee) => (
                    <option key={employee.employeeId} value={employee.employeeId}>{employee.employeeCode} — {employee.fullName}</option>
                  ))}
                </select>
              </label>
              <label className="form-field"><span>Vai trò tại kho</span>
                <select onChange={(event) => setAssignmentRole(event.target.value)} value={assignmentRole}>
                  <option value="Manager">Quản lý kho</option><option value="Staff">Nhân viên kho</option>
                  <option value="QualityControl">Nhân viên QC</option>
                </select>
              </label>
              <button disabled={saving} type="submit">Phân công</button>
            </form>
            <div className="table-scroll">
              <table className="data-table">
                <thead><tr><th>Nhân viên</th><th>Vai trò</th><th>Từ ngày</th><th>Đến ngày</th><th /></tr></thead>
                <tbody>{assignments.map((assignment) => (
                  <tr key={assignment.warehouseEmployeeId}>
                    <td>{assignment.employeeCode} — {assignment.employeeName}</td>
                    <td>{assignment.assignmentRole}</td><td>{assignment.assignedFrom}</td>
                    <td>{assignment.assignedTo ?? 'Đang hiệu lực'}</td>
                    <td>{assignment.assignedTo ? null : (
                      <button disabled={saving} onClick={() => void perform(() =>
                        apiClient.delete(`/api/admin/warehouses/${selectedWarehouse.warehouseId}/assignments/${assignment.warehouseEmployeeId}`),
                      )} type="button">Kết thúc</button>
                    )}</td>
                  </tr>
                ))}</tbody>
              </table>
            </div>
          </>
        ) : <p>Chưa có kho để phân công.</p>}
      </section>
    </div>
  )
}

interface WarehouseHierarchyRowProps {
  warehouse: WarehouseResponse
  warehouses: WarehouseResponse[]
  saving: boolean
  onSave: (
    warehouse: WarehouseResponse,
    warehouseType: WarehouseResponse['warehouseType'],
    parentWarehouseId: number | null,
  ) => Promise<void>
}

function WarehouseHierarchyRow({ warehouse, warehouses, saving, onSave }: WarehouseHierarchyRowProps) {
  const [warehouseType, setWarehouseType] = useState<WarehouseResponse['warehouseType']>(warehouse.warehouseType)
  const [parentWarehouseId, setParentWarehouseId] = useState(
    warehouse.parentWarehouseId?.toString() ?? '',
  )
  const parents = warehouses.filter(
    (candidate) => candidate.warehouseType === 'Central' && candidate.warehouseId !== warehouse.warehouseId,
  )

  return (
    <tr>
      <td>{warehouse.warehouseCode} — {warehouse.warehouseName}</td>
      <td>
        <select onChange={(event) => setWarehouseType(event.target.value as WarehouseResponse['warehouseType'])} value={warehouseType}>
          <option value="Unclassified">Chưa phân loại</option><option value="Central">Kho tổng</option>
          <option value="Branch">Kho con</option>
        </select>
      </td>
      <td>
        <select
          disabled={warehouseType !== 'Branch'}
          onChange={(event) => setParentWarehouseId(event.target.value)}
          value={warehouseType === 'Branch' ? parentWarehouseId : ''}
        >
          <option value="">Chọn kho tổng</option>
          {parents.map((parent) => <option key={parent.warehouseId} value={parent.warehouseId}>{parent.warehouseCode}</option>)}
        </select>
      </td>
      <td>
        <button
          disabled={saving || (warehouseType === 'Branch' && !parentWarehouseId)}
          onClick={() => void onSave(
            warehouse,
            warehouseType,
            warehouseType === 'Branch' ? Number(parentWarehouseId) : null,
          )}
          type="button"
        >Lưu</button>
      </td>
    </tr>
  )
}

export default AdminManagementPage
