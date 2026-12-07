const tokenStorageKey = 'commercial-wms.access-token'

export function getAccessToken(): string | null {
  return sessionStorage.getItem(tokenStorageKey)
}

export function setAccessToken(token: string): void {
  sessionStorage.setItem(tokenStorageKey, token)
}

export function clearAccessToken(): void {
  sessionStorage.removeItem(tokenStorageKey)
}
