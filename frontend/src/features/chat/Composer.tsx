import { useEffect, useRef } from 'react'
import type { KeyboardEvent } from 'react'
import { ArrowUp, Square } from 'lucide-react'
import { cn } from '../../lib/utils'

interface Props {
  value: string
  disabled: boolean
  busy: boolean
  placeholder: string
  onChange: (value: string) => void
  onSubmit: () => void
  onStop: () => void
}

// Matches the [MaxLength] on the server's ChatRequest.
const maxMessageLength = 4000

export function Composer({ value, disabled, busy, placeholder, onChange, onSubmit, onStop }: Props) {
  const ref = useRef<HTMLTextAreaElement>(null)
  const overLimit = value.length > maxMessageLength
  const canSend = value.trim().length > 0 && !overLimit && !disabled && !busy

  useEffect(() => {
    const el = ref.current
    if (!el) return
    el.style.height = '0px'
    el.style.height = `${Math.min(el.scrollHeight, 180)}px`
  }, [value])

  const keyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (event.key === 'Enter' && !event.shiftKey) {
      event.preventDefault()
      if (canSend) onSubmit()
    }
  }

  return (
    <div className="shrink-0 border-t border-line bg-canvas/85 px-3 pb-[max(0.75rem,env(safe-area-inset-bottom))] pt-3 backdrop-blur sm:px-6">
      <div className="mx-auto w-full max-w-3xl">
        <div
          className={cn(
            'flex items-end gap-2 rounded-2xl border border-line bg-surface p-1.5 pl-4 shadow-soft transition-[border-color,box-shadow] duration-150',
            'focus-within:border-accent focus-within:shadow-[0_0_0_3px_var(--color-accent-soft)]',
            disabled && 'opacity-60',
          )}
        >
          <textarea
            ref={ref}
            rows={1}
            value={value}
            disabled={disabled}
            onChange={(event) => onChange(event.target.value)}
            onKeyDown={keyDown}
            placeholder={placeholder}
            aria-label="Message"
            className="scroll-area max-h-[180px] min-h-[40px] flex-1 resize-none bg-transparent py-2 text-[15px] leading-6 text-ink outline-none placeholder:text-muted/70 disabled:cursor-not-allowed"
          />
          {busy ? (
            <button
              type="button"
              aria-label="Stop generating"
              onClick={onStop}
              className="focus-ring grid h-10 w-10 shrink-0 place-items-center rounded-xl bg-ink text-canvas transition-[background-color,transform] duration-150 hover:opacity-90 active:scale-95"
            >
              <Square size={13} strokeWidth={0} fill="currentColor" />
            </button>
          ) : (
            <button
              type="button"
              aria-label="Send message"
              disabled={!canSend}
              onClick={onSubmit}
              className={cn(
                'focus-ring grid h-10 w-10 shrink-0 place-items-center rounded-xl transition-[background-color,transform,color] duration-150',
                canSend ? 'bg-accent text-accent-fg hover:bg-accent-strong active:scale-95' : 'bg-surface-2 text-muted',
              )}
            >
              <ArrowUp size={18} strokeWidth={2.25} />
            </button>
          )}
        </div>
        <p className="mt-2 hidden text-center text-[11px] text-muted sm:block">
          {overLimit
            ? `${value.length} / ${maxMessageLength} characters — too long to send`
            : 'Enter to send · Shift + Enter for a new line'}
        </p>
      </div>
    </div>
  )
}
