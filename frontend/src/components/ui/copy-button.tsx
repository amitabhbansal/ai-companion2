import { useEffect, useState } from 'react'
import { Check, Copy } from 'lucide-react'
import { cn } from '../../lib/utils'

export function CopyButton({ text, className }: { text: string; className?: string }) {
  const [copied, setCopied] = useState(false)

  useEffect(() => {
    if (!copied) return
    const timer = setTimeout(() => setCopied(false), 1600)
    return () => clearTimeout(timer)
  }, [copied])

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(text)
      setCopied(true)
    } catch {
      // Clipboard can be unavailable (insecure context / denied permission); fail quietly.
    }
  }

  return (
    <button
      type="button"
      onClick={() => void copy()}
      aria-label={copied ? 'Copied' : 'Copy message'}
      title={copied ? 'Copied' : 'Copy'}
      className={cn(
        'focus-ring inline-flex h-7 items-center gap-1 rounded-lg px-1.5 text-[11px] transition-colors',
        copied ? 'text-accent' : 'text-muted hover:bg-surface-2 hover:text-ink',
        className,
      )}
    >
      {copied ? <Check size={13} /> : <Copy size={13} />}
      <span>{copied ? 'Copied' : 'Copy'}</span>
    </button>
  )
}
