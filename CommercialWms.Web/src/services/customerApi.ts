import { apiClient } from './apiClient'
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

const encode = (value: number) => encodeURIComponent(String(value))

export const customerRoutes = {
  customers: '/api/customers',
  customer: (id: number) => `/api/customers/${encode(id)}`,
  addresses: (customerId: number) => `/api/customers/${encode(customerId)}/addresses`,
  address: (customerId: number, addressId: number) =>
    `/api/customers/${encode(customerId)}/addresses/${encode(addressId)}`,
  customerTypes: '/api/customer-types',
  customerType: (id: number) => `/api/customer-types/${encode(id)}`,
}

export const customerApi = {
  getCustomers: () => apiClient.get<CustomerResponse[]>(customerRoutes.customers),
  createCustomer: (request: CustomerCreateRequest) =>
    apiClient.post<CustomerResponse>(customerRoutes.customers, request),
  updateCustomer: (id: number, request: CustomerUpdateRequest) =>
    apiClient.put<CustomerResponse>(customerRoutes.customer(id), request),
  deleteCustomer: (id: number) => apiClient.delete(customerRoutes.customer(id)),

  getCustomerTypes: () => apiClient.get<CustomerTypeResponse[]>(customerRoutes.customerTypes),
  createCustomerType: (request: CustomerTypeCreateRequest) =>
    apiClient.post<CustomerTypeResponse>(customerRoutes.customerTypes, request),
  updateCustomerType: (id: number, request: CustomerTypeUpdateRequest) =>
    apiClient.put<CustomerTypeResponse>(customerRoutes.customerType(id), request),
  deleteCustomerType: (id: number) => apiClient.delete(customerRoutes.customerType(id)),

  getAddresses: (customerId: number) =>
    apiClient.get<CustomerAddressResponse[]>(customerRoutes.addresses(customerId)),
  getAddress: (customerId: number, addressId: number) =>
    apiClient.get<CustomerAddressResponse>(customerRoutes.address(customerId, addressId)),
  createAddress: (customerId: number, request: CustomerAddressCreateRequest) =>
    apiClient.post<CustomerAddressResponse>(customerRoutes.addresses(customerId), request),
  updateAddress: (
    customerId: number,
    addressId: number,
    request: CustomerAddressUpdateRequest,
  ) => apiClient.put<CustomerAddressResponse>(customerRoutes.address(customerId, addressId), request),
  deleteAddress: (customerId: number, addressId: number) =>
    apiClient.delete(customerRoutes.address(customerId, addressId)),
}
