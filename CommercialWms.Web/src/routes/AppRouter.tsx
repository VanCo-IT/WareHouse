import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom'
import type { ReactNode } from 'react'
import AppLayout from '../layouts/AppLayout'
import BrandsPage from '../pages/BrandsPage'
import CategoriesPage from '../pages/CategoriesPage'
import CountriesPage from '../pages/CountriesPage'
import CurrenciesPage from '../pages/CurrenciesPage'
import CustomersPage from '../pages/CustomersPage'
import DashboardPage from '../pages/DashboardPage'
import InventoryPage from '../pages/InventoryPage'
import ManufacturersPage from '../pages/ManufacturersPage'
import OutboundPage from '../pages/OutboundPage'
import ProductsPage from '../pages/ProductsPage'
import ReportsPage from '../pages/ReportsPage'
import ReceivingPage from '../pages/ReceivingPage'
import SupplierDetailPage from '../pages/SupplierDetailPage'
import SuppliersPage from '../pages/SuppliersPage'
import UnitsPage from '../pages/UnitsPage'
import WarehousesPage from '../pages/WarehousesPage'
import AdminManagementPage from '../pages/AdminManagementPage'
import RequestsPage from '../pages/RequestsPage'
import ExternalDispatchPage from '../pages/ExternalDispatchPage'
import FunctionalPermissionManagementPage from '../pages/FunctionalPermissionManagementPage'
import type { AuthenticatedUserResponse } from '../pages/LoginPage'

interface AppRouterProps {
  user: AuthenticatedUserResponse
  onLogout: () => void
}

function AppRouter({ user, onLogout }: AppRouterProps) {
  const isSystemAdmin = user.roles.includes('SystemAdmin')
  const isVanCoAdmin = user.userName === 'VanCoAdmin' && isSystemAdmin
  const isTester = user.roles.includes('VanCoTester')
  const defaultPath = isVanCoAdmin
    ? '/system-admin'
    : isTester
      ? '/products'
      : [
        ['requests.view', '/requests'],
        ['dashboard.view', '/dashboard'],
        ['products.view', '/products'],
        ['categories.view', '/categories'],
        ['countries.view', '/countries'],
        ['currencies.view', '/currencies'],
        ['customers.view', '/customers'],
        ['units.view', '/units'],
        ['manufacturers.view', '/manufacturers'],
        ['brands.view', '/brands'],
        ['suppliers.view', '/suppliers'],
        ['warehouses.view', '/warehouses'],
        ['receiving.view', '/receiving'],
        ['outbound.view', '/outbound'],
        ['inventory.view', '/inventory'],
        ['external-dispatches.view', '/external-dispatches'],
        ['reports.view', '/reports'],
      ].find(([permissionCode]) => user.functionalPermissions.includes(permissionCode))?.[1]
        ?? '/no-access'
  const roleRestrictedPage = (
    element: ReactNode,
    testerAllowed = false,
    systemAdminAllowed = false,
    permissionCode?: string,
  ) => {
    if (isSystemAdmin && !systemAdminAllowed && !isVanCoAdmin) {
      return <Navigate replace to="/system-admin" />
    }
    if (isTester && !testerAllowed) {
      return <Navigate replace to="/products" />
    }
    if (permissionCode && !user.functionalPermissions.includes(permissionCode)) {
      return <Navigate replace to={defaultPath} />
    }
    return element
  }

  return (
    <BrowserRouter>
      <Routes>
        <Route element={<AppLayout onLogout={onLogout} user={user} />}>
          <Route element={<Navigate replace to={defaultPath} />} path="/" />
          <Route element={roleRestrictedPage(<DashboardPage />, false, false, 'dashboard.view')} path="/dashboard" />
          <Route element={roleRestrictedPage(<CategoriesPage />, false, false, 'categories.view')} path="/categories" />
          <Route element={roleRestrictedPage(<CountriesPage />, false, false, 'countries.view')} path="/countries" />
          <Route element={roleRestrictedPage(<CurrenciesPage />, false, false, 'currencies.view')} path="/currencies" />
          <Route element={roleRestrictedPage(<CustomersPage />, false, false, 'customers.view')} path="/customers" />
          <Route element={roleRestrictedPage(<UnitsPage />, false, false, 'units.view')} path="/units" />
          <Route element={roleRestrictedPage(<ManufacturersPage />, false, false, 'manufacturers.view')} path="/manufacturers" />
          <Route element={roleRestrictedPage(<BrandsPage />, false, false, 'brands.view')} path="/brands" />
          <Route element={roleRestrictedPage(<ProductsPage />, true, false, 'products.view')} path="/products" />
          <Route element={roleRestrictedPage(<SuppliersPage />, false, false, 'suppliers.view')} path="/suppliers" />
          <Route element={roleRestrictedPage(<SupplierDetailPage />, false, false, 'suppliers.view')} path="/suppliers/:id" />
          <Route element={roleRestrictedPage(<WarehousesPage />, false, false, 'warehouses.view')} path="/warehouses" />
          <Route element={<Navigate replace to={defaultPath} />} path="/admin" />
          <Route
            element={isVanCoAdmin ? <AdminManagementPage user={user} /> : <Navigate replace to={defaultPath} />}
            path="/system-admin"
          />
          <Route
            element={isVanCoAdmin ? <FunctionalPermissionManagementPage /> : <Navigate replace to={defaultPath} />}
            path="/system-admin/functional-permissions"
          />
          <Route element={<p role="status">Tài khoản chưa được cấp quyền chức năng.</p>} path="/no-access" />
          <Route element={roleRestrictedPage(<RequestsPage user={user} />, false, false, 'requests.view')} path="/requests/:id?" />
          <Route element={roleRestrictedPage(<ReceivingPage user={user} />, true, false, 'receiving.view')} path="/receiving" />
          <Route element={roleRestrictedPage(<InventoryPage />, false, false, 'inventory.view')} path="/inventory" />
          <Route element={roleRestrictedPage(<OutboundPage />, true, false, 'outbound.view')} path="/outbound" />
          <Route element={roleRestrictedPage(<ExternalDispatchPage user={user} />, false, false, 'external-dispatches.view')} path="/external-dispatches" />
          <Route element={roleRestrictedPage(<ReportsPage />, false, false, 'reports.view')} path="/reports" />
          <Route element={<Navigate replace to="/" />} path="*" />
        </Route>
      </Routes>
    </BrowserRouter>
  )
}

export { AppRouter }
