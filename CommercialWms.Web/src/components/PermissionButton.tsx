import { createContext, useContext } from 'react'
import type { ButtonHTMLAttributes, ReactNode } from 'react'

const FunctionalPermissionContext = createContext<ReadonlySet<string>>(new Set())

export function FunctionalPermissionProvider({
  permissions,
  children,
}: {
  permissions: string[]
  children: ReactNode
}) {
  return (
    <FunctionalPermissionContext.Provider value={new Set(permissions)}>
      {children}
    </FunctionalPermissionContext.Provider>
  )
}

export function PermissionButton({
  permissionCode,
  ...buttonProps
}: ButtonHTMLAttributes<HTMLButtonElement> & { permissionCode: string }) {
  const permissions = useContext(FunctionalPermissionContext)
  if (!permissions.has(permissionCode)) {
    return null
  }

  return <button {...buttonProps} />
}
