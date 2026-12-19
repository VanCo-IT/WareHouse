import { useMemo, useState } from 'react'
import type { FormEvent } from 'react'
import {
  DataTable,
  ErrorBanner,
  Modal,
  NoticeBanner,
  PageHeading,
  ResourceOverview,
  StatusBadge,
  ValidationSummary,
} from '../components/Ui'
import { PermissionButton } from '../components/PermissionButton'
import { useApiQuery } from '../hooks/useApiQuery'
import { ApiError, getErrorMessage } from '../services/apiClient'
import { customerApi, customerRoutes } from '../services/customerApi'
import type {
  CustomerAddressCreateRequest,
  CustomerAddressResponse,
  CustomerAddressUpdateRequest,
  CustomerCreateRequest,
  CustomerResponse,
  CustomerTypeCreateRequest,
  CustomerTypeResponse,
  CustomerTypeUpdateRequest,
  CustomerUpdateRequest,
} from '../types/contracts'

type CustomerDialogValue = CustomerResponse | null | undefined
type CustomerTypeDialogValue = CustomerTypeResponse | null | undefined
type AddressDialogValue = CustomerAddressResponse | null | undefined

const EMPTY_CUSTOMERS: CustomerResponse[] = []
const EMPTY_CUSTOMER_TYPES: CustomerTypeResponse[] = []
const EMPTY_ADDRESSES: CustomerAddressResponse[] = []

function CustomerDialog({
  customer,
  types,
  onClose,
  onSaved,
}: {
  customer: CustomerResponse | null
  types: CustomerTypeResponse[]
  onClose: () => void
  onSaved: () => void
}) {
  const [customerCode, setCustomerCode] = useState(customer?.customerCode ?? '')
  const [customerName, setCustomerName] = useState(customer?.customerName ?? '')
  const [customerTypeId, setCustomerTypeId] = useState(
    customer ? String(customer.customerTypeId) : '',
  )
  const [taxCode, setTaxCode] = useState(customer?.taxCode ?? '')
  const [phone, setPhone] = useState(customer?.phone ?? '')
  const [email, setEmail] = useState(customer?.email ?? '')
  const [isActive, setIsActive] = useState(customer?.isActive ?? true)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [validationMessages, setValidationMessages] = useState<string[]>([])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setValidationMessages([])

    const code = customerCode.trim()
    const name = customerName.trim()
    const typeId = Number(customerTypeId)
    const values = {
      taxCode: taxCode.trim() || null,
      phone: phone.trim() || null,
      email: email.trim() || null,
    }
    const errors: string[] = []
    if (code.length === 0 || code.length > 30) errors.push('Mã khách hàng phải có từ 1 đến 30 ký tự.')
    if (name.length === 0 || name.length > 180) errors.push('Tên khách hàng phải có từ 1 đến 180 ký tự.')
    if (!Number.isInteger(typeId) || typeId < 1) errors.push('Vui lòng chọn loại khách hàng.')
    if (values.taxCode && values.taxCode.length > 40) errors.push('Mã số thuế không được vượt quá 40 ký tự.')
    if (values.phone && values.phone.length > 30) errors.push('Số điện thoại không được vượt quá 30 ký tự.')
    if (values.email && values.email.length > 150) errors.push('Email không được vượt quá 150 ký tự.')
    if (errors.length > 0) {
      setValidationMessages(errors)
      return
    }

    setSaving(true)
    try {
      if (customer) {
        const request: CustomerUpdateRequest = {
          customerCode: code,
          customerName: name,
          customerTypeId: typeId,
          ...values,
          isActive,
        }
        await customerApi.updateCustomer(customer.customerId, request)
      } else {
        const request: CustomerCreateRequest = {
          customerCode: code,
          customerName: name,
          customerTypeId: typeId,
          ...values,
          isActive,
        }
        await customerApi.createCustomer(request)
      }
      onSaved()
    } catch (reason) {
      setError(getErrorMessage(reason))
      if (reason instanceof ApiError) {
        setValidationMessages(Object.values(reason.validationErrors).flat())
      }
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal onClose={onClose} title={customer ? 'Cập nhật khách hàng' : 'Thêm khách hàng'} wide>
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        <ValidationSummary messages={validationMessages} />
        <div className="form-grid">
          <label className="form-field">
            <span>Mã khách hàng <b>*</b></span>
            <input autoFocus maxLength={30} onChange={(event) => setCustomerCode(event.target.value)} required value={customerCode} />
          </label>
          <label className="form-field">
            <span>Tên khách hàng <b>*</b></span>
            <input maxLength={180} onChange={(event) => setCustomerName(event.target.value)} required value={customerName} />
          </label>
          <label className="form-field">
            <span>Loại khách hàng <b>*</b></span>
            <select onChange={(event) => setCustomerTypeId(event.target.value)} required value={customerTypeId}>
              <option value="">Chọn loại khách hàng</option>
              {types.map((type) => (
                <option key={type.customerTypeId} value={type.customerTypeId}>
                  {type.typeCode} — {type.typeName}
                </option>
              ))}
            </select>
          </label>
          <label className="form-field">
            <span>Mã số thuế</span>
            <input maxLength={40} onChange={(event) => setTaxCode(event.target.value)} value={taxCode} />
          </label>
          <label className="form-field">
            <span>Số điện thoại</span>
            <input maxLength={30} onChange={(event) => setPhone(event.target.value)} value={phone} />
          </label>
          <label className="form-field">
            <span>Email</span>
            <input maxLength={150} onChange={(event) => setEmail(event.target.value)} type="email" value={email} />
          </label>
        </div>
        <label className="checkbox-field">
          <input checked={isActive} onChange={(event) => setIsActive(event.target.checked)} type="checkbox" />
          <span>Đang hoạt động</span>
        </label>
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Hủy</button>
          <PermissionButton className="btn btn-primary" disabled={saving} permissionCode={customer ? 'customers.update' : 'customers.create'} type="submit">
            {saving ? 'Đang lưu…' : 'Lưu khách hàng'}
          </PermissionButton>
        </div>
      </form>
    </Modal>
  )
}

function CustomerTypeDialog({
  customerType,
  onClose,
  onSaved,
}: {
  customerType: CustomerTypeResponse | null
  onClose: () => void
  onSaved: () => void
}) {
  const [typeCode, setTypeCode] = useState(customerType?.typeCode ?? '')
  const [typeName, setTypeName] = useState(customerType?.typeName ?? '')
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [validationMessages, setValidationMessages] = useState<string[]>([])

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setValidationMessages([])
    const code = typeCode.trim()
    const name = typeName.trim()
    const errors: string[] = []
    if (code.length === 0 || code.length > 30) errors.push('Mã loại khách hàng phải có từ 1 đến 30 ký tự.')
    if (name.length === 0 || name.length > 100) errors.push('Tên loại khách hàng phải có từ 1 đến 100 ký tự.')
    if (errors.length > 0) {
      setValidationMessages(errors)
      return
    }

    setSaving(true)
    try {
      if (customerType) {
        const request: CustomerTypeUpdateRequest = { typeCode: code, typeName: name }
        await customerApi.updateCustomerType(customerType.customerTypeId, request)
      } else {
        const request: CustomerTypeCreateRequest = { typeCode: code, typeName: name }
        await customerApi.createCustomerType(request)
      }
      onSaved()
    } catch (reason) {
      setError(getErrorMessage(reason))
      if (reason instanceof ApiError) {
        setValidationMessages(Object.values(reason.validationErrors).flat())
      }
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal onClose={onClose} title={customerType ? 'Cập nhật loại khách hàng' : 'Thêm loại khách hàng'}>
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        <ValidationSummary messages={validationMessages} />
        <label className="form-field">
          <span>Mã loại <b>*</b></span>
          <input autoFocus maxLength={30} onChange={(event) => setTypeCode(event.target.value)} required value={typeCode} />
        </label>
        <label className="form-field">
          <span>Tên loại <b>*</b></span>
          <input maxLength={100} onChange={(event) => setTypeName(event.target.value)} required value={typeName} />
        </label>
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Hủy</button>
          <PermissionButton className="btn btn-primary" disabled={saving} permissionCode={customerType ? 'customer-types.update' : 'customer-types.create'} type="submit">
            {saving ? 'Đang lưu…' : 'Lưu loại khách hàng'}
          </PermissionButton>
        </div>
      </form>
    </Modal>
  )
}

function CustomerAddressDialog({
  customerId,
  address,
  onClose,
  onSaved,
}: {
  customerId: number
  address: CustomerAddressResponse | null
  onClose: () => void
  onSaved: () => void
}) {
  const [addressLine, setAddressLine] = useState(address?.addressLine ?? '')
  const [province, setProvince] = useState(address?.province ?? '')
  const [district, setDistrict] = useState(address?.district ?? '')
  const [isDefault, setIsDefault] = useState(address?.isDefault ?? false)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    const line = addressLine.trim()
    const provinceValue = province.trim() || null
    const districtValue = district.trim() || null
    if (line.length === 0 || line.length > 300) {
      setError('Địa chỉ phải có từ 1 đến 300 ký tự.')
      return
    }
    if ((provinceValue?.length ?? 0) > 100 || (districtValue?.length ?? 0) > 100) {
      setError('Tỉnh/thành và quận/huyện không được vượt quá 100 ký tự.')
      return
    }

    setSaving(true)
    try {
      const request: CustomerAddressCreateRequest = {
        addressLine: line,
        province: provinceValue,
        district: districtValue,
        isDefault,
      }
      if (address) {
        const update: CustomerAddressUpdateRequest = request
        await customerApi.updateAddress(customerId, address.addressId, update)
      } else {
        await customerApi.createAddress(customerId, request)
      }
      onSaved()
    } catch (reason) {
      setError(getErrorMessage(reason))
    } finally {
      setSaving(false)
    }
  }

  return (
    <Modal onClose={onClose} title={address ? 'Cập nhật địa chỉ' : 'Thêm địa chỉ'}>
      <form className="form-stack" onSubmit={(event) => void submit(event)}>
        {error ? <ErrorBanner message={error} /> : null}
        <label className="form-field">
          <span>Địa chỉ <b>*</b></span>
          <textarea autoFocus maxLength={300} onChange={(event) => setAddressLine(event.target.value)} required rows={3} value={addressLine} />
        </label>
        <div className="form-grid">
          <label className="form-field">
            <span>Tỉnh/thành</span>
            <input maxLength={100} onChange={(event) => setProvince(event.target.value)} value={province} />
          </label>
          <label className="form-field">
            <span>Quận/huyện</span>
            <input maxLength={100} onChange={(event) => setDistrict(event.target.value)} value={district} />
          </label>
        </div>
        <label className="checkbox-field">
          <input checked={isDefault} onChange={(event) => setIsDefault(event.target.checked)} type="checkbox" />
          <span>Địa chỉ mặc định giao hàng</span>
        </label>
        <div className="modal-actions">
          <button className="btn btn-secondary" disabled={saving} onClick={onClose} type="button">Hủy</button>
          <PermissionButton className="btn btn-primary" disabled={saving} permissionCode={address ? 'customer-addresses.update' : 'customer-addresses.create'} type="submit">
            {saving ? 'Đang lưu…' : 'Lưu địa chỉ'}
          </PermissionButton>
        </div>
      </form>
    </Modal>
  )
}

function CustomersPage() {
  const customersQuery = useApiQuery<CustomerResponse[]>(customerRoutes.customers)
  const typesQuery = useApiQuery<CustomerTypeResponse[]>(customerRoutes.customerTypes)
  const [selectedId, setSelectedId] = useState<number | null>(null)
  const addressesQuery = useApiQuery<CustomerAddressResponse[]>(
    selectedId === null ? null : customerRoutes.addresses(selectedId),
  )
  const [dialogCustomer, setDialogCustomer] = useState<CustomerDialogValue>(undefined)
  const [dialogType, setDialogType] = useState<CustomerTypeDialogValue>(undefined)
  const [dialogAddress, setDialogAddress] = useState<AddressDialogValue>(undefined)
  const [search, setSearch] = useState('')
  const [statusFilter, setStatusFilter] = useState('all')
  const [actionError, setActionError] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const customers = customersQuery.data ?? EMPTY_CUSTOMERS
  const types = typesQuery.data ?? EMPTY_CUSTOMER_TYPES
  const addresses = addressesQuery.data ?? EMPTY_ADDRESSES
  const selectedCustomer = customers.find((item) => item.customerId === selectedId) ?? null
  const activeCustomerCount = customers.filter((customer) => customer.isActive).length

  const filteredCustomers = useMemo(() => {
    const normalized = search.trim().toLocaleLowerCase('vi')
    return customers.filter((customer) => {
      const matchesSearch = normalized.length === 0
        || customer.customerCode.toLocaleLowerCase('vi').includes(normalized)
        || customer.customerName.toLocaleLowerCase('vi').includes(normalized)
        || (customer.taxCode ?? '').toLocaleLowerCase('vi').includes(normalized)
        || (customer.phone ?? '').toLocaleLowerCase('vi').includes(normalized)
      const matchesStatus = statusFilter === 'all'
        || (statusFilter === 'active' ? customer.isActive : !customer.isActive)
      return matchesSearch && matchesStatus
    })
  }, [customers, search, statusFilter])

  function reloadCustomers() {
    customersQuery.reload()
  }

  async function deleteCustomer(customer: CustomerResponse) {
    if (!window.confirm(`Xóa khách hàng "${customer.customerName}"?`)) return
    setActionError(null)
    setNotice(null)
    try {
      await customerApi.deleteCustomer(customer.customerId)
      if (selectedId === customer.customerId) setSelectedId(null)
      setNotice('Đã xóa khách hàng.')
      reloadCustomers()
    } catch (reason) {
      setActionError(getErrorMessage(reason))
    }
  }

  async function deleteCustomerType(type: CustomerTypeResponse) {
    if (!window.confirm(`Xóa loại khách hàng "${type.typeName}"?`)) return
    setActionError(null)
    setNotice(null)
    try {
      await customerApi.deleteCustomerType(type.customerTypeId)
      setNotice('Đã xóa loại khách hàng.')
      typesQuery.reload()
    } catch (reason) {
      setActionError(getErrorMessage(reason))
    }
  }

  async function deleteAddress(address: CustomerAddressResponse) {
    if (selectedId === null || !window.confirm(`Xóa địa chỉ "${address.addressLine}"?`)) return
    setActionError(null)
    setNotice(null)
    try {
      await customerApi.deleteAddress(selectedId, address.addressId)
      setNotice('Đã xóa địa chỉ.')
      addressesQuery.reload()
    } catch (reason) {
      setActionError(getErrorMessage(reason))
    }
  }

  function customerSaved() {
    setDialogCustomer(undefined)
    setNotice(dialogCustomer ? 'Đã cập nhật khách hàng.' : 'Đã thêm khách hàng.')
    setActionError(null)
    reloadCustomers()
  }

  function typeSaved() {
    setDialogType(undefined)
    setNotice(dialogType ? 'Đã cập nhật loại khách hàng.' : 'Đã thêm loại khách hàng.')
    setActionError(null)
    typesQuery.reload()
    customersQuery.reload()
  }

  function addressSaved() {
    setDialogAddress(undefined)
    setNotice(dialogAddress ? 'Đã cập nhật địa chỉ.' : 'Đã thêm địa chỉ.')
    setActionError(null)
    addressesQuery.reload()
  }

  const customerColumns = [
    {
      key: 'customer',
      title: 'Khách hàng',
      render: (customer: CustomerResponse) => (
        <span className="contact-summary">
          <strong className="table-primary">{customer.customerName}</strong>
          <small className="code-text">{customer.customerCode}</small>
        </span>
      ),
    },
    {
      key: 'type',
      title: 'Loại',
      render: (customer: CustomerResponse) => `${customer.customerTypeCode} — ${customer.customerTypeName}`,
    },
    {
      key: 'contact',
      title: 'Liên hệ',
      render: (customer: CustomerResponse) => (
        <span className="contact-summary">
          {customer.phone ?? '—'}
          <small>{customer.email ?? ''}</small>
        </span>
      ),
    },
    {
      key: 'status',
      title: 'Trạng thái',
      render: (customer: CustomerResponse) => <StatusBadge active={customer.isActive} />,
    },
    {
      key: 'actions',
      title: 'Thao tác',
      align: 'right' as const,
      render: (customer: CustomerResponse) => (
        <div className="row-actions">
          <PermissionButton
            className="btn btn-small btn-secondary"
            onClick={() => setSelectedId(customer.customerId)}
            permissionCode="customer-addresses.view"
            type="button"
          >
            Địa chỉ
          </PermissionButton>
          <PermissionButton className="btn btn-small btn-secondary" onClick={() => setDialogCustomer(customer)} permissionCode="customers.update" type="button">
            Sửa
          </PermissionButton>
          <PermissionButton className="btn btn-small btn-danger-ghost" onClick={() => void deleteCustomer(customer)} permissionCode="customers.delete" type="button">
            Xóa
          </PermissionButton>
        </div>
      ),
    },
  ]

  const typeColumns = [
    { key: 'code', title: 'Mã loại', render: (type: CustomerTypeResponse) => type.typeCode },
    { key: 'name', title: 'Tên loại', render: (type: CustomerTypeResponse) => type.typeName },
    {
      key: 'actions',
      title: 'Thao tác',
      align: 'right' as const,
      render: (type: CustomerTypeResponse) => (
        <div className="row-actions">
          <PermissionButton className="btn btn-small btn-secondary" onClick={() => setDialogType(type)} permissionCode="customer-types.update" type="button">Sửa</PermissionButton>
          <PermissionButton className="btn btn-small btn-danger-ghost" onClick={() => void deleteCustomerType(type)} permissionCode="customer-types.delete" type="button">Xóa</PermissionButton>
        </div>
      ),
    },
  ]

  const addressColumns = [
    {
      key: 'address',
      title: 'Địa chỉ',
      render: (address: CustomerAddressResponse) => (
        <span className="contact-summary">
          <strong>{address.addressLine}</strong>
          <small>{[address.district, address.province].filter(Boolean).join(', ') || 'Chưa khai báo khu vực'}</small>
        </span>
      ),
    },
    {
      key: 'default',
      title: 'Mặc định',
      render: (address: CustomerAddressResponse) => address.isDefault ? 'Mặc định giao hàng' : '—',
    },
    {
      key: 'actions',
      title: 'Thao tác',
      align: 'right' as const,
      render: (address: CustomerAddressResponse) => (
        <div className="row-actions">
          <PermissionButton className="btn btn-small btn-secondary" onClick={() => setDialogAddress(address)} permissionCode="customer-addresses.update" type="button">Sửa</PermissionButton>
          <PermissionButton className="btn btn-small btn-danger-ghost" onClick={() => void deleteAddress(address)} permissionCode="customer-addresses.delete" type="button">Xóa</PermissionButton>
        </div>
      ),
    },
  ]

  return (
    <div className="wms-page customers-page">
      <PageHeading
        action={
          <PermissionButton
            className="btn btn-primary"
            disabled={types.length === 0 || typesQuery.loading}
            onClick={() => setDialogCustomer(null)}
            permissionCode="customers.create"
            type="button"
          >
            <span className="button-plus">+</span> Thêm khách hàng
          </PermissionButton>
        }
        description="Quản lý khách hàng, phân loại và địa chỉ giao hàng dùng cho đơn bán."
        title="Khách hàng"
      />
      <ResourceOverview
        description="Hồ sơ khách hàng, phân loại và địa chỉ giao hàng dùng cho đơn bán."
        icon="customer"
        metrics={[
          { label: 'Khách hàng', value: customersQuery.loading ? '…' : customersQuery.error ? '—' : `${customers.length}`, tone: 'blue' },
          { label: 'Đang hoạt động', value: customersQuery.loading ? '…' : customersQuery.error ? '—' : `${activeCustomerCount}`, tone: 'teal' },
          { label: 'Loại khách', value: typesQuery.loading ? '…' : typesQuery.error ? '—' : `${types.length}`, tone: 'violet' },
          { label: 'Địa chỉ đang xem', value: selectedId === null ? '—' : addressesQuery.loading ? '…' : addressesQuery.error ? '—' : `${addresses.length}`, tone: 'amber' },
        ]}
        title="Danh bạ khách hàng"
      />
      {notice ? <NoticeBanner message={notice} onDismiss={() => setNotice(null)} /> : null}
      {actionError ? <ErrorBanner message={actionError} /> : null}
      {customersQuery.error ? <ErrorBanner message={customersQuery.error} onRetry={customersQuery.reload} /> : null}
      {!typesQuery.loading && !typesQuery.error && types.length === 0 ? (
        <ErrorBanner message="Chưa có loại khách hàng. Hãy tạo loại khách trước khi thêm khách hàng." />
      ) : null}

      <section className="panel data-panel">
        <div className="table-toolbar">
          <div className="table-toolbar-copy">
            <strong>Danh sách khách hàng</strong>
            <span>{customersQuery.loading ? 'Đang đồng bộ…' : `${filteredCustomers.length} bản ghi`}</span>
          </div>
          <div className="table-filters">
            <label className="search-box">
              <span aria-hidden="true">⌕</span>
              <input
                aria-label="Tìm khách hàng"
                onChange={(event) => setSearch(event.target.value)}
                placeholder="Tìm mã, tên, liên hệ..."
                value={search}
              />
            </label>
            <select aria-label="Lọc trạng thái khách hàng" onChange={(event) => setStatusFilter(event.target.value)} value={statusFilter}>
              <option value="all">Tất cả trạng thái</option>
              <option value="active">Đang hoạt động</option>
              <option value="inactive">Ngừng hoạt động</option>
            </select>
          </div>
        </div>
        <DataTable
          columns={customerColumns}
          emptyMessage={search ? 'Không tìm thấy khách hàng phù hợp.' : 'Chưa có khách hàng nào.'}
          getKey={(customer) => customer.customerId}
          loading={customersQuery.loading}
          rows={filteredCustomers}
        />
      </section>

      <section className="panel data-panel">
        <div className="table-toolbar">
          <div className="table-toolbar-copy">
            <strong>Loại khách hàng</strong>
            <span>{typesQuery.loading ? 'Đang đồng bộ…' : `${types.length} loại`}</span>
          </div>
          <PermissionButton className="btn btn-secondary" onClick={() => setDialogType(null)} permissionCode="customer-types.create" type="button">
            <span className="button-plus">+</span> Thêm loại
          </PermissionButton>
        </div>
        {typesQuery.error ? <ErrorBanner message={typesQuery.error} onRetry={typesQuery.reload} /> : null}
        <DataTable
          columns={typeColumns}
          emptyMessage="Chưa có loại khách hàng."
          getKey={(type) => type.customerTypeId}
          loading={typesQuery.loading}
          rows={types}
        />
      </section>

      {selectedCustomer ? (
        <section className="panel data-panel">
          <div className="table-toolbar">
            <div className="table-toolbar-copy">
              <strong>Địa chỉ — {selectedCustomer.customerName}</strong>
              <span>{addressesQuery.loading ? 'Đang đồng bộ…' : `${addresses.length} địa chỉ`}</span>
            </div>
            <div className="row-actions">
              <button className="btn btn-secondary" onClick={() => setSelectedId(null)} type="button">Đóng</button>
              <PermissionButton className="btn btn-primary" onClick={() => setDialogAddress(null)} permissionCode="customer-addresses.create" type="button">
                <span className="button-plus">+</span> Thêm địa chỉ
              </PermissionButton>
            </div>
          </div>
          {addressesQuery.error ? <ErrorBanner message={addressesQuery.error} onRetry={addressesQuery.reload} /> : null}
          <DataTable
            columns={addressColumns}
            emptyMessage="Khách hàng chưa có địa chỉ. Địa chỉ đầu tiên sẽ được đặt làm mặc định."
            getKey={(address) => address.addressId}
            loading={addressesQuery.loading}
            rows={addresses}
          />
        </section>
      ) : null}

      {dialogCustomer !== undefined ? (
        <CustomerDialog
          customer={dialogCustomer}
          key={dialogCustomer?.customerId ?? 'new'}
          onClose={() => setDialogCustomer(undefined)}
          onSaved={customerSaved}
          types={types}
        />
      ) : null}
      {dialogType !== undefined ? (
        <CustomerTypeDialog
          customerType={dialogType}
          key={dialogType?.customerTypeId ?? 'new'}
          onClose={() => setDialogType(undefined)}
          onSaved={typeSaved}
        />
      ) : null}
      {dialogAddress !== undefined && selectedId !== null ? (
        <CustomerAddressDialog
          address={dialogAddress}
          customerId={selectedId}
          key={dialogAddress?.addressId ?? 'new'}
          onClose={() => setDialogAddress(undefined)}
          onSaved={addressSaved}
        />
      ) : null}
    </div>
  )
}

export default CustomersPage
