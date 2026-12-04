import type { AccessTokenResponse } from '../types/api'

export interface AuthSession {
  accessToken: string
  refreshToken: string
}

// localStorage rather than sessionStorage so closing the tab does not sign the user out.
const storageKey = 'ai-companion2.session'

const listeners = new Set<(session: AuthSession | null) => void>()

function load(): AuthSession | null {
  try {
    const raw = localStorage.getItem(storageKey)
    if (!raw) return null
    const parsed = JSON.parse(raw) as Partial<AuthSession>
    return parsed.accessToken ? { accessToken: parsed.accessToken, refreshToken: parsed.refreshToken ?? '' } : null
  } catch {
    return null
  }
}

let current = load()

export const getSession = () => current

export function setSession(next: AuthSession | null) {
  current = next
  if (next) localStorage.setItem(storageKey, JSON.stringify(next))
  else localStorage.removeItem(storageKey)
  listeners.forEach((listener) => listener(next))
}

export function subscribeToSession(listener: (session: AuthSession | null) => void) {
  listeners.add(listener)
  return () => {
    listeners.delete(listener)
  }
}

export const sessionFrom = (response: AccessTokenResponse): AuthSession => ({
  accessToken: response.accessToken,
  refreshToken: response.refreshToken,
})
