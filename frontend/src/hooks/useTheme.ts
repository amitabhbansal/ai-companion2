import { useEffect, useState } from 'react'

export type ThemeId = 'aurora' | 'editorial' | 'signal' | 'bloom'
export type ModePreference = 'light' | 'dark' | 'system'
export type ResolvedMode = 'light' | 'dark'

export interface ThemeMeta {
  id: ThemeId
  name: string
  tagline: string
  // [canvas, surface, accent] swatches for the picker preview, per mode.
  preview: Record<ResolvedMode, [string, string, string]>
}

// Palettes only — typography, radii and bubble shapes are shared (Aurora layout).
export const themes: ThemeMeta[] = [
  {
    id: 'aurora',
    name: 'Aurora',
    tagline: 'Indigo & mint',
    preview: { light: ['#f4f5fb', '#ffffff', '#5b5bd6'], dark: ['#0d0f1e', '#161930', '#7272ee'] },
  },
  {
    id: 'editorial',
    name: 'Editorial',
    tagline: 'Paper & terracotta',
    preview: { light: ['#f7f4ed', '#fffdf8', '#a8512f'], dark: ['#171410', '#201c16', '#d98a6a'] },
  },
  {
    id: 'signal',
    name: 'Signal',
    tagline: 'Monochrome & lime',
    preview: { light: ['#ffffff', '#f2f2f3', '#0a0a0b'], dark: ['#09090b', '#18181b', '#c6f432'] },
  },
  {
    id: 'bloom',
    name: 'Bloom',
    tagline: 'Peach & rose',
    preview: { light: ['#fff6f1', '#ffffff', '#d9537f'], dark: ['#1c1420', '#271b2c', '#ef7aa1'] },
  },
]

// Defaults: Aurora palette in dark mode. Both are persisted to localStorage.
const defaultTheme: ThemeId = 'aurora'
const defaultMode: ModePreference = 'dark'
const themeKey = 'ai-companion.theme'
const modeKey = 'ai-companion.mode'
const themeIds = new Set<string>(themes.map((theme) => theme.id))

const readTheme = (): ThemeId => {
  const stored = localStorage.getItem(themeKey)
  return stored && themeIds.has(stored) ? (stored as ThemeId) : defaultTheme
}
const readMode = (): ModePreference => {
  const stored = localStorage.getItem(modeKey)
  return stored === 'light' || stored === 'dark' || stored === 'system' ? stored : defaultMode
}
const systemQuery = () => window.matchMedia('(prefers-color-scheme: dark)')

export interface ThemeState {
  theme: ThemeId
  mode: ModePreference
  resolvedMode: ResolvedMode
  setTheme: (theme: ThemeId) => void
  setMode: (mode: ModePreference) => void
}

export function useTheme(): ThemeState {
  const [theme, setTheme] = useState<ThemeId>(readTheme)
  const [mode, setMode] = useState<ModePreference>(readMode)
  const [systemDark, setSystemDark] = useState(() => systemQuery().matches)

  useEffect(() => {
    const query = systemQuery()
    const onChange = (event: MediaQueryListEvent) => setSystemDark(event.matches)
    query.addEventListener('change', onChange)
    return () => query.removeEventListener('change', onChange)
  }, [])

  const resolvedMode: ResolvedMode = mode === 'system' ? (systemDark ? 'dark' : 'light') : mode

  useEffect(() => {
    const root = document.documentElement
    root.dataset.theme = theme
    root.dataset.mode = resolvedMode
    localStorage.setItem(themeKey, theme)
    localStorage.setItem(modeKey, mode)
  }, [theme, mode, resolvedMode])

  return { theme, mode, resolvedMode, setTheme, setMode }
}
