import { cn, hueFor, initials } from '../../lib/utils'

const sizes = {
  sm: 'h-8 w-8 text-[11px]',
  md: 'h-10 w-10 text-xs',
  lg: 'h-14 w-14 text-base',
  xl: 'h-20 w-20 text-2xl',
}

interface Props {
  name: string
  size?: keyof typeof sizes
  className?: string
}

// Designed so a real image can later replace the initials without touching callers.
// Lightness comes from mode-level CSS vars so the tint reads well in light and dark.
export function CompanionAvatar({ name, size = 'md', className }: Props) {
  const hue = hueFor(name)
  return (
    <span
      aria-hidden
      className={cn('grid shrink-0 place-items-center rounded-full font-semibold tracking-wide transition-colors duration-300', sizes[size], className)}
      style={{ background: `hsl(${hue} 42% var(--avatar-bg-l))`, color: `hsl(${hue} 38% var(--avatar-fg-l))` }}
    >
      {initials(name)}
    </span>
  )
}
