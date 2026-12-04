import { Menu } from 'lucide-react'
import { Brand } from '../components/Brand'

interface Props {
  onOpenMenu: () => void
  title: string
}

// Compact top bar shown only on small screens where the sidebar is a drawer.
export function PageHeader({ onOpenMenu, title }: Props) {
  return (
    <header className="flex h-14 shrink-0 items-center gap-3 border-b border-line bg-canvas/85 px-3 backdrop-blur md:hidden">
      <button
        type="button"
        aria-label="Open navigation"
        onClick={onOpenMenu}
        className="focus-ring grid h-10 w-10 place-items-center rounded-lg text-ink-2 hover:bg-surface-2"
      >
        <Menu size={20} />
      </button>
      <span className="text-[15px] font-semibold text-ink">{title}</span>
      <Brand className="ml-auto scale-90" />
    </header>
  )
}
