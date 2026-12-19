import { useEffect, useMemo, useState } from 'react'
import { ErrorBanner, PageHeading } from '../components/Ui'
import { useApiQuery } from '../hooks/useApiQuery'
import { apiClient, getErrorMessage } from '../services/apiClient'

interface PermissionDefinition {
  code: string
  moduleCode: string
  moduleName: string
  actionName: string
  displayName: string
  sortOrder: number
  isActive: boolean
}

interface PermissionRole {
  roleType: string
  name: string
  displayName: string
}

interface UserPermissionSummary {
  userId: number
  userName: string
  employeeId: number | null
  isActive: boolean
  roles: string[]
  warehouseRoles: string[]
  effectivePermissionCodes: string[]
  overrides: Record<string, boolean>
}

interface RolePermissionResponse {
  roleType: string
  roleName: string
  permissions: Array<{ permissionCode: string; isActive: boolean; isGranted: boolean }>
}

type Selection =
  | { kind: 'role'; roleType: string; name: string }
  | { kind: 'user'; userId: number }

interface PermissionAction {
  code: string
  label: string
}

interface PermissionGroup {
  moduleCode: string
  moduleName: string
  actions: PermissionAction[]
  permissions: PermissionDefinition[]
}

const apiPath = '/api/admin/functional-permissions'
const emptyCatalog: PermissionDefinition[] = []
const standardActions: PermissionAction[] = [
  { code: 'view', label: 'Xem' },
  { code: 'create', label: 'Thêm' },
  { code: 'update', label: 'Sửa' },
  { code: 'delete', label: 'Xóa' },
]

function FunctionalPermissionManagementPage() {
  const [selection, setSelection] = useState<Selection | null>(null)
  const [drafts, setDrafts] = useState<Record<string, boolean>>({})
  const [saving, setSaving] = useState(false)
  const [mutationError, setMutationError] = useState<string | null>(null)
  const [successMessage, setSuccessMessage] = useState<string | null>(null)
  const [inheritedResult, setInheritedResult] = useState<{
    key: string
    permissionCodes: ReadonlySet<string>
    error: string | null
  }>({ key: '', permissionCodes: new Set(), error: null })

  const catalogQuery = useApiQuery<PermissionDefinition[]>(`${apiPath}/catalog`)
  const rolesQuery = useApiQuery<PermissionRole[]>(`${apiPath}/roles`)
  const usersQuery = useApiQuery<UserPermissionSummary[]>(`${apiPath}/users`)
  const selectedRole = selection?.kind === 'role' ? selection : null
  const rolePath = selectedRole
    ? `${apiPath}/roles/${encodeURIComponent(selectedRole.roleType)}/${encodeURIComponent(selectedRole.name)}`
    : null
  const rolePermissionsQuery = useApiQuery<RolePermissionResponse>(rolePath)
  const catalog = catalogQuery.data ?? emptyCatalog
  const users = usersQuery.data ?? []
  const selectedUser = selection?.kind === 'user'
    ? users.find((user) => user.userId === selection.userId) ?? null
    : null
  const protectedUser = selectedUser !== null
    && (selectedUser.userName === 'VanCoAdmin' || selectedUser.roles.includes('SystemAdmin'))
  const userRoleKey = selectedUser && !protectedUser
    ? `${selectedUser.userId}|${[
      ...selectedUser.roles.map((name) => `System:${name}`),
      ...selectedUser.warehouseRoles.map((name) => `Warehouse:${name}`),
    ].sort().join('|')}`
    : ''
  const currentInheritedResult = inheritedResult.key === userRoleKey ? inheritedResult : null
  const inheritedPermissionCodes = currentInheritedResult?.permissionCodes ?? new Set<string>()
  const inheritedLoading = selectedUser !== null && !protectedUser && currentInheritedResult === null
  const inheritedError = protectedUser ? null : currentInheritedResult?.error ?? null
  const loading = catalogQuery.loading || rolesQuery.loading || usersQuery.loading
  const error = mutationError
    ?? inheritedError
    ?? catalogQuery.error
    ?? rolesQuery.error
    ?? usersQuery.error
    ?? rolePermissionsQuery.error

  const groupedPermissions = useMemo(() => {
    const groups = new Map<string, PermissionGroup>()
    for (const permission of catalog) {
      let group = groups.get(permission.moduleCode)
      if (!group) {
        group = {
          moduleCode: permission.moduleCode,
          moduleName: permission.moduleName,
          actions: [],
          permissions: [],
        }
        groups.set(permission.moduleCode, group)
      }
      group.permissions.push(permission)
      const actionCode = permission.code.slice(permission.moduleCode.length + 1)
      if (!group.actions.some((action) => action.code === actionCode)) {
        group.actions.push({ code: actionCode, label: permission.actionName })
      }
    }

    return [...groups.values()].map((group) => {
      const availableCodes = new Set(group.actions.map((action) => action.code))
      const extraActions = group.actions
        .filter((action) => !standardActions.some((standard) => standard.code === action.code))
        .sort((left, right) => {
          const leftOrder = group.permissions.find(
            (permission) => permission.code === `${group.moduleCode}.${left.code}`,
          )?.sortOrder ?? Number.MAX_SAFE_INTEGER
          const rightOrder = group.permissions.find(
            (permission) => permission.code === `${group.moduleCode}.${right.code}`,
          )?.sortOrder ?? Number.MAX_SAFE_INTEGER
          return leftOrder - rightOrder
        })
      return {
        ...group,
        actions: [
          ...standardActions.filter((action) => availableCodes.has(action.code)),
          ...extraActions,
        ],
      }
    })
  }, [catalog])

  useEffect(() => {
    if (selection?.kind !== 'user' || userRoleKey === '') return

    let active = true
    const roleRequests = userRoleKey.split('|').slice(1).map((key) => {
      const separatorIndex = key.indexOf(':')
      const roleType = key.slice(0, separatorIndex)
      const roleName = key.slice(separatorIndex + 1)
      return apiClient.get<RolePermissionResponse>(
        `${apiPath}/roles/${encodeURIComponent(roleType)}/${encodeURIComponent(roleName)}`,
      )
    })

    void Promise.all(roleRequests)
      .then((responses) => {
        if (active) {
          setInheritedResult({
            key: userRoleKey,
            permissionCodes: new Set(
              responses.flatMap((response) => response.permissions
                .filter((permission) => permission.isActive && permission.isGranted)
                .map((permission) => permission.permissionCode)),
            ),
            error: null,
          })
        }
      })
      .catch((reason: unknown) => {
        if (active) {
          setInheritedResult({
            key: userRoleKey,
            permissionCodes: new Set(),
            error: getErrorMessage(reason),
          })
        }
      })

    return () => {
      active = false
    }
  }, [selection?.kind, userRoleKey])

  function reload() {
    setMutationError(null)
    setSuccessMessage(null)
    setDrafts({})
    catalogQuery.reload()
    rolesQuery.reload()
    usersQuery.reload()
    rolePermissionsQuery.reload()
  }

  function isCurrentlyGranted(permissionCode: string): boolean {
    if (selection?.kind === 'role') {
      return rolePermissionsQuery.data?.permissions
        .find((item) => item.permissionCode === permissionCode)?.isGranted ?? false
    }
    return selectedUser?.effectivePermissionCodes.includes(permissionCode) ?? false
  }

  function isChecked(permissionCode: string): boolean {
    return drafts[permissionCode] ?? isCurrentlyGranted(permissionCode)
  }

  function togglePermission(permissionCode: string, isGranted: boolean) {
    setSuccessMessage(null)
    setDrafts((current) => {
      const next = { ...current }
      if (isGranted === isCurrentlyGranted(permissionCode)) {
        delete next[permissionCode]
      } else {
        next[permissionCode] = isGranted
      }
      return next
    })
  }

  async function saveChanges() {
    if (selection === null || Object.keys(drafts).length === 0) return

    const changes = Object.entries(drafts)
    const savedSelection = selection
    setSaving(true)
    setMutationError(null)
    setSuccessMessage(null)
    try {
      for (const [permissionCode, isGranted] of changes) {
        const encodedCode = encodeURIComponent(permissionCode)
        if (savedSelection.kind === 'role') {
          await apiClient.put(
            `${apiPath}/roles/${encodeURIComponent(savedSelection.roleType)}/${encodeURIComponent(savedSelection.name)}/${encodedCode}`,
            { isGranted },
          )
        } else {
          const matchesRoleDefault = inheritedPermissionCodes.has(permissionCode) === isGranted
          await apiClient.put(
            `${apiPath}/users/${savedSelection.userId}/overrides/${encodedCode}`,
            { isGranted: matchesRoleDefault ? null : isGranted },
          )
        }
      }

      if (savedSelection.kind === 'role') {
        const refreshedRole = await apiClient.get<RolePermissionResponse>(
          `${apiPath}/roles/${encodeURIComponent(savedSelection.roleType)}/${encodeURIComponent(savedSelection.name)}`,
        )
        const permissionsByCode = new Map(
          refreshedRole.permissions.map((permission) => [permission.permissionCode, permission.isGranted]),
        )
        if (changes.some(([code, expected]) => permissionsByCode.get(code) !== expected)) {
          throw new Error('Dữ liệu quyền vai trò sau khi tải lại chưa khớp với thay đổi vừa lưu.')
        }
      } else {
        const refreshedUsers = await apiClient.get<UserPermissionSummary[]>(`${apiPath}/users`)
        const refreshedUser = refreshedUsers.find((user) => user.userId === savedSelection.userId)
        if (!refreshedUser || changes.some(([code, expected]) => (
          refreshedUser.effectivePermissionCodes.includes(code) !== expected
        ))) {
          throw new Error('Quyền hiệu lực sau khi tải lại chưa khớp với thay đổi vừa lưu.')
        }
      }

      setDrafts({})
      setSuccessMessage('Đã lưu và xác nhận quyền mới từ máy chủ.')
      catalogQuery.reload()
      usersQuery.reload()
      rolePermissionsQuery.reload()
    } catch (saveError) {
      setMutationError(`Không thể xác nhận toàn bộ thay đổi. ${getErrorMessage(saveError)}`)
    } finally {
      setSaving(false)
    }
  }

  const rolePermissionsReady = selection?.kind !== 'role'
    || (!rolePermissionsQuery.loading && rolePermissionsQuery.data !== null)
  const userPermissionsReady = selection?.kind !== 'user'
    || (selectedUser !== null && !inheritedLoading && inheritedError === null)
  const tableReady = selection !== null && rolePermissionsReady && userPermissionsReady
  const canEdit = !saving && (selection?.kind !== 'user' || !protectedUser)

  return (
    <section className="page-stack">
      <PageHeading
        eyebrow="Bảo mật hệ thống"
        title="Quản lý quyền chức năng"
        description="Chọn vai trò hoặc tài khoản, đánh dấu quyền cần có rồi lưu thay đổi."
      />
      {error ? <ErrorBanner message={error} /> : null}
      {loading ? <p role="status">Đang tải danh mục quyền...</p> : null}
      {successMessage ? <p className="permission-feedback permission-feedback-success" role="status">{successMessage}</p> : null}

      <section className="panel permission-manager">
        <div className="permission-toolbar">
          <label className="field">
            <span>Vai trò</span>
            <select
              onChange={(event) => {
                const role = rolesQuery.data?.find(
                  (item) => `${item.roleType}:${item.name}` === event.target.value,
                )
                setDrafts({})
                setSuccessMessage(null)
                setSelection(role ? { kind: 'role', roleType: role.roleType, name: role.name } : null)
              }}
              value={selection?.kind === 'role' ? `${selection.roleType}:${selection.name}` : ''}
            >
              <option value="">Chọn vai trò...</option>
              {(rolesQuery.data ?? []).map((role) => (
                <option key={`${role.roleType}:${role.name}`} value={`${role.roleType}:${role.name}`}>
                  {role.displayName} ({role.roleType})
                </option>
              ))}
            </select>
          </label>
          <label className="field">
            <span>Tài khoản</span>
            <select
              onChange={(event) => {
                setDrafts({})
                setSuccessMessage(null)
                setSelection(event.target.value
                  ? { kind: 'user', userId: Number(event.target.value) }
                  : null)
              }}
              value={selection?.kind === 'user' ? String(selection.userId) : ''}
            >
              <option value="">Chọn tài khoản...</option>
              {users.map((user) => (
                <option key={user.userId} value={user.userId}>
                  {user.userName}{user.isActive ? '' : ' (đã khóa)'}
                </option>
              ))}
            </select>
          </label>
          <div className="permission-toolbar-actions">
            <button className="btn btn-secondary" disabled={saving} onClick={reload} type="button">
              Tải lại
            </button>
            <button
              className="btn btn-primary"
              disabled={!canEdit || Object.keys(drafts).length === 0 || !tableReady}
              onClick={() => void saveChanges()}
              type="button"
            >
              {saving ? 'Đang lưu...' : `Lưu thay đổi${Object.keys(drafts).length ? ` (${Object.keys(drafts).length})` : ''}`}
            </button>
          </div>
        </div>

        {selectedUser ? (
          <div className="permission-selection-summary">
            <div>
              <strong>{selectedUser.userName}</strong>
              <span>
                Vai trò: {[...selectedUser.roles, ...selectedUser.warehouseRoles].join(', ') || 'không có'}
              </span>
            </div>
            <div className="permission-summary-counts">
              <span>Đang có {selectedUser.effectivePermissionCodes.length} quyền hiệu lực</span>
              <span>Kế thừa {inheritedPermissionCodes.size} quyền từ vai trò</span>
            </div>
            {protectedUser ? (
              <p className="permission-protected-note">
                VanCoAdmin và tài khoản quản trị hệ thống được bảo vệ, không thể chỉnh sửa quyền riêng.
              </p>
            ) : null}
          </div>
        ) : null}
        {selection?.kind === 'role' ? (
          <p className="permission-selection-summary">
            Đang chỉnh quyền mặc định của vai trò. Thay đổi chỉ có hiệu lực sau khi lưu.
          </p>
        ) : null}
        {selection?.kind === 'user' && inheritedLoading ? (
          <p role="status">Đang tải quyền mặc định từ các vai trò...</p>
        ) : null}
        {selection === null ? (
          <p className="permission-empty-state">Chọn một vai trò hoặc tài khoản để xem quyền.</p>
        ) : null}

        {tableReady ? (
          <div className="permission-table-list">
            {groupedPermissions.map((group) => (
              <section className="permission-module" key={group.moduleCode}>
                <h2>{group.moduleName}</h2>
                <div className="permission-table-scroll">
                  <table className="permission-table">
                    <thead>
                      <tr>
                        <th scope="col">Chức năng</th>
                        {group.actions.map((action) => (
                          <th key={action.code} scope="col">{action.label}</th>
                        ))}
                      </tr>
                    </thead>
                    <tbody>
                      <tr>
                        <th scope="row">{group.moduleName}</th>
                        {group.actions.map((action) => {
                          const permission = group.permissions.find(
                            (item) => item.code === `${group.moduleCode}.${action.code}`,
                          )
                          if (!permission) return <td key={action.code}>—</td>
                          return (
                            <td key={action.code}>
                              <input
                                aria-label={`${group.moduleName}: ${action.label}`}
                                checked={isChecked(permission.code)}
                                disabled={!canEdit || !permission.isActive}
                                onChange={(event) => togglePermission(permission.code, event.target.checked)}
                                title={permission.isActive ? undefined : 'Quyền không hoạt động'}
                                type="checkbox"
                              />
                            </td>
                          )
                        })}
                      </tr>
                    </tbody>
                  </table>
                </div>
              </section>
            ))}
          </div>
        ) : null}
      </section>
    </section>
  )
}

export default FunctionalPermissionManagementPage
