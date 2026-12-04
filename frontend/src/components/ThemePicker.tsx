import { useEffect, useId, useRef, useState } from 'react'
import { Check, Monitor, Moon, Palette, Sun } from 'lucide-react'
import { themes, type ModePreference, type ThemeState } from '../hooks/useTheme'
import { cn } from '../lib/utils'

interface Props {
  state: ThemeState
  align?: 'up' | 'down'
  compact?: boolean
  className?: string
}

const modes: { id: ModePreference; label: string; Icon: typeof Sun }[] = [
  { id: 'light', label: 'Light', Icon: Sun },
  { id: 'dark', label: 'Dark', Icon: Moon },
  { id: 'system', label: 'Auto', Icon: Monitor },
]

export function ThemePicker({ state, align = 'up', compact = false, className }: Props) {
  const [open, setOpen] = useState(false)
  const rootRef = useRef<HTMLDivElement>(null)
  const panelId = useId()

  useEffect(() => {
    if (!open) return
    const onPointerDown = (event: PointerEvent) => {
      if (!rootRef.current?.contains(event.target as Node)) setOpen(false)
    }
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setOpen(false)
    }
    document.addEventListener('pointerdown', onPointerDown)
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('pointerdown', onPointerDown)
      document.removeEventListener('keydown', onKeyDown)
    }
  }, [open])

  const current = themes.find((theme) => theme.id === state.theme) ?? themes[0]

  return (
    <div ref={rootRef} className={cn('relative', className)}>
      <button
        type="button"
        aria-expanded={open}
        aria-controls={panelId}
        onClick={() => setOpen((value) => !value)}
        className={cn(
          'focus-ring flex items-center gap-2.5 rounded-xl text-sm text-ink-2 transition-colors hover:bg-surface-3/70 hover:text-ink',
          compact ? 'h-10 w-10 justify-center' : 'w-full px-3 py-2',
        )}
        aria-label={compact ? 'Appearance' : undefined}
      >
        <Palette size={16} className="text-muted" />
        {!compact && (
          <>
            <span className="flex-1 text-left">Appearance</span>
            <span className="flex gap-1">
              {current.preview[state.resolvedMode].map((color) => (
                <span key={color} className="h-3 w-3 rounded-full ring-1 ring-line-strong/60" style={{ background: color }} />
              ))}
            </span>
          </>
        )}
      </button>

      {open && (
        <div
          id={panelId}
          role="dialog"
          aria-label="Appearance"
          className={cn(
            'absolute z-50 w-[min(300px,calc(100vw-32px))] rounded-2xl border border-line bg-surface p-3 shadow-float animate-scale-in',
            align === 'up' ? 'bottom-[calc(100%+8px)] left-0' : 'right-0 top-[calc(100%+8px)]',
          )}
        >
          <p className="px-1 pb-2 text-[11px] font-semibold uppercase tracking-[0.14em] text-muted">Mode</p>
          <div className="grid grid-cols-3 gap-1 rounded-xl bg-surface-2 p-1">
            {modes.map(({ id, label, Icon }) => (
              <button
                key={id}
                type="button"
                onClick={() => state.setMode(id)}
                aria-pressed={state.mode === id}
                className={cn(
                  'focus-ring flex h-9 items-center justify-center gap-1.5 rounded-lg text-sm transition-colors',
                  state.mode === id ? 'bg-surface text-ink shadow-soft' : 'text-muted hover:text-ink',
                )}
              >
                <Icon size={15} /> {label}
              </button>
            ))}
          </div>

          <p className="px-1 pb-2 pt-4 text-[11px] font-semibold uppercase tracking-[0.14em] text-muted">Colours</p>
          <ul className="space-y-1">
            {themes.map((theme) => {
              const active = theme.id === state.theme
              const [canvas, surface, accent] = theme.preview[state.resolvedMode]
              return (
                <li key={theme.id}>
                  <button
                    type="button"
                    onClick={() => state.setTheme(theme.id)}
                    aria-pressed={active}
                    className={cn(
                      'focus-ring flex w-full items-center gap-3 rounded-xl border p-2 text-left transition-colors',
                      active ? 'border-accent/50 bg-accent-soft/60' : 'border-transparent hover:bg-surface-2',
                    )}
                  >
                    <span
                      className="grid h-10 w-14 shrink-0 grid-cols-[1fr_auto] gap-1 rounded-lg border border-line-strong/50 p-1"
                      style={{ background: canvas }}
                      aria-hidden
                    >
                      <span className="rounded-[3px]" style={{ background: surface }} />
                      <span className="w-3 rounded-[3px]" style={{ background: accent }} />
                    </span>
                    <span className="min-w-0 flex-1">
                      <span className="block text-sm font-semibold text-ink">{theme.name}</span>
                      <span className="block truncate text-xs text-muted">{theme.tagline}</span>
                    </span>
                    {active && <Check size={16} className="shrink-0 text-accent" />}
                  </button>
                </li>
              )
            })}
          </ul>
        </div>
      )}
    </div>
  )
}
