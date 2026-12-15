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
import type { AuthenticatedUserResponse } from '../pages/LoginPage'

interface AppRouterProps {
  user: AuthenticatedUserResponse
  onLogout: () => void
}

function AppRouter({ user, onLogout }: AppRouterProps) {
  const isSystemAdmin = user.roles.includes('SystemAdmin')
  const isTester = user.roles.includes('VanCoTester')
  const defaultPath = isSystemAdmin
    ? '/system-admin'
    : isTester
      ? '/products'
      : user.warehouseScopes.length > 0
        ? '/requests'
        : '/dashboard'
  const roleRestrictedPage = (
    element: ReactNode,
    testerAllowed = false,
    systemAdminAllowed = false,
  ) => {
    if (isSystemAdmin && !systemAdminAllowed) {
      return <Navigate replace to="/system-admin" />
    }
    if (isTester && !testerAllowed) {
      return <Navigate replace to="/products" />
    }
    return element
  }

  return (
    <BrowserRouter>
      <Routes>
        <Route element={<AppLayout onLogout={onLogout} user={user} />}>
          <Route element={<Navigate replace to={defaultPath} />} path="/" />
          <Route element={roleRestrictedPage(<DashboardPage />)} path="/dashboard" />
          <Route element={roleRestrictedPage(<CategoriesPage />)} path="/categories" />
          <Route element={roleRestrictedPage(<CountriesPage />)} path="/countries" />
          <Route element={roleRestrictedPage(<CurrenciesPage />)} path="/currencies" />
          <Route element={roleRestrictedPage(<CustomersPage />)} path="/customers" />
          <Route element={roleRestrictedPage(<UnitsPage />)} path="/units" />
          <Route element={roleRestrictedPage(<ManufacturersPage />)} path="/manufacturers" />
          <Route element={roleRestrictedPage(<BrandsPage />)} path="/brands" />
          <Route element={roleRestrictedPage(<ProductsPage />, true)} path="/products" />
          <Route element={roleRestrictedPage(<SuppliersPage />)} path="/suppliers" />
          <Route element={roleRestrictedPage(<SupplierDetailPage />)} path="/suppliers/:id" />
          <Route element={roleRestrictedPage(<WarehousesPage />)} path="/warehouses" />
          <Route element={<Navigate replace to={defaultPath} />} path="/admin" />
          <Route
            element={isSystemAdmin ? <AdminManagementPage user={user} /> : <Navigate replace to={defaultPath} />}
            path="/system-admin"
          />
          <Route element={roleRestrictedPage(<RequestsPage user={user} />)} path="/requests/:id?" />
          <Route element={roleRestrictedPage(<ReceivingPage />, true)} path="/receiving" />
          <Route element={roleRestrictedPage(<InventoryPage />)} path="/inventory" />
          <Route element={roleRestrictedPage(<OutboundPage />, true)} path="/outbound" />
          <Route element={roleRestrictedPage(<ExternalDispatchPage user={user} />)} path="/external-dispatches" />
          <Route element={roleRestrictedPage(<ReportsPage />)} path="/reports" />
          <Route element={<Navigate replace to="/" />} path="*" />
        </Route>
      </Routes>
    </BrowserRouter>
  )
}

export { AppRouter }
