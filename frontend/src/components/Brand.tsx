import { cn } from '../lib/utils'

export function Brand({ className }: { className?: string }) {
  return (
    <div className={cn('flex items-center gap-2.5', className)}>
      <span className="grid h-8 w-8 place-items-center rounded-full bg-accent font-display text-lg leading-none text-accent-fg">
        a
      </span>
      <span className="font-display text-[17px] font-semibold tracking-tight text-ink">Companion</span>
    </div>
  )
}
