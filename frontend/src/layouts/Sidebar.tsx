import { LogOut, MessageSquareText, Pencil, Plus, Trash2, Users, X } from 'lucide-react'
import type { Companion, ConversationListItem } from '../types/api'
import { Brand } from '../components/Brand'
import { ThemePicker } from '../components/ThemePicker'
import { CompanionAvatar } from '../components/ui/avatar'
import type { ThemeState } from '../hooks/useTheme'
import { cn, formatRelative, previewText } from '../lib/utils'

interface Props {
  open: boolean
  loading: boolean
  themeState: ThemeState
  companions: Companion[]
  conversations: ConversationListItem[]
  activeCompanionId: string | null
  activeConversationId: string | null
  companionsViewActive: boolean
  onClose: () => void
  onNewCompanion: () => void
  onOpenCompanions: () => void
  onSelectCompanion: (companion: Companion) => void
  onEditCompanion: (companion: Companion) => void
  onDeleteCompanion: (companion: Companion) => void
  onSelectConversation: (conversation: ConversationListItem) => void
  onDeleteConversation: (conversation: ConversationListItem) => void
  onSignOut: () => void
}

export function Sidebar({
  open,
  loading,
  themeState,
  companions,
  conversations,
  activeCompanionId,
  activeConversationId,
  companionsViewActive,
  onClose,
  onNewCompanion,
  onOpenCompanions,
  onSelectCompanion,
  onEditCompanion,
  onDeleteCompanion,
  onSelectConversation,
  onDeleteConversation,
  onSignOut,
}: Props) {
  return (
    <>
      <div
        aria-hidden
        onClick={onClose}
        className={cn(
          'fixed inset-0 z-30 bg-ink/30 backdrop-blur-[2px] transition-opacity duration-300 md:hidden',
          open ? 'opacity-100' : 'pointer-events-none opacity-0',
        )}
      />
      <aside
        className={cn(
          'fixed inset-y-0 left-0 z-40 flex w-[290px] max-w-[85vw] flex-col border-r border-line bg-surface-2/95 backdrop-blur transition-transform duration-300 ease-[cubic-bezier(.2,.7,.2,1)]',
          'md:static md:z-auto md:w-[280px] md:max-w-none md:translate-x-0 md:bg-surface-2/70',
          open ? 'translate-x-0 shadow-float md:shadow-none' : '-translate-x-full',
        )}
      >
        <div className="flex h-16 items-center justify-between px-5">
          <Brand />
          <button
            type="button"
            aria-label="Close navigation"
            onClick={onClose}
            className="focus-ring grid h-9 w-9 place-items-center rounded-lg text-muted hover:bg-surface-3 hover:text-ink md:hidden"
          >
            <X size={18} />
          </button>
        </div>

        <div className="px-3">
          <button
            type="button"
            onClick={onNewCompanion}
            className="focus-ring flex h-10 w-full items-center justify-center gap-2 rounded-xl bg-accent text-sm font-medium text-accent-fg transition-[background-color,transform] duration-150 hover:bg-accent-strong active:scale-[0.98]"
          >
            <Plus size={16} /> New companion
          </button>
          <button
            type="button"
            onClick={onOpenCompanions}
            className={cn(
              'focus-ring mt-2 flex h-10 w-full items-center gap-2.5 rounded-xl px-3 text-sm font-medium transition-colors',
              companionsViewActive ? 'bg-surface text-ink shadow-soft' : 'text-ink-2 hover:bg-surface-3/70 hover:text-ink',
            )}
          >
            <Users size={16} className="text-muted" /> All companions
          </button>
        </div>

        <nav className="scroll-area mt-4 min-h-0 flex-1 overflow-y-auto px-3 pb-3">
          <SectionLabel>Companions</SectionLabel>
          {loading ? (
            <SkeletonRows count={3} />
          ) : companions.length === 0 ? (
            <p className="px-3 py-2 text-[13px] leading-relaxed text-muted">Create a companion to begin.</p>
          ) : (
            <ul className="space-y-0.5">
              {companions.map((companion) => {
                const active = activeCompanionId === companion.id && !activeConversationId
                return (
                  <li key={companion.id} className="group/row relative">
                    <button
                      type="button"
                      onClick={() => onSelectCompanion(companion)}
                      className={cn(
                        'focus-ring flex w-full items-center gap-3 rounded-xl py-2 pl-2.5 pr-14 text-left transition-colors',
                        active ? 'bg-surface shadow-soft' : 'hover:bg-surface-3/70',
                      )}
                    >
                      <CompanionAvatar name={companion.name} size="sm" />
                      <span className="min-w-0 flex-1">
                        <span className="block truncate text-sm font-medium text-ink">{companion.name}</span>
                        <span className="block truncate text-xs text-muted">{companion.relationshipType}</span>
                      </span>
                    </button>

                    {/* Siblings of the row button, since nesting buttons is invalid. */}
                    <div className="absolute right-1.5 top-1/2 flex -translate-y-1/2 gap-0.5 opacity-0 transition-opacity duration-150 group-hover/row:opacity-100 focus-within:opacity-100 [@media(hover:none)]:opacity-100">
                      <button
                        type="button"
                        aria-label={`Edit ${companion.name}`}
                        onClick={() => onEditCompanion(companion)}
                        className="focus-ring grid h-7 w-7 place-items-center rounded-lg text-muted transition-colors hover:bg-surface-3 hover:text-ink"
                      >
                        <Pencil size={13} />
                      </button>
                      <button
                        type="button"
                        aria-label={`Delete ${companion.name}`}
                        onClick={() => onDeleteCompanion(companion)}
                        className="focus-ring grid h-7 w-7 place-items-center rounded-lg text-muted transition-colors hover:bg-danger-soft hover:text-danger"
                      >
                        <Trash2 size={13} />
                      </button>
                    </div>
                  </li>
                )
              })}
            </ul>
          )}

          <SectionLabel className="mt-6">Recent</SectionLabel>
          {loading ? (
            <SkeletonRows count={4} />
          ) : conversations.length === 0 ? (
            <p className="px-3 py-2 text-[13px] leading-relaxed text-muted">Your conversations will appear here.</p>
          ) : (
            <ul className="space-y-0.5">
              {conversations.map((item) => {
                const active = activeConversationId === item.id
                return (
                  <li key={item.id} className="group/row relative">
                    <button
                      type="button"
                      onClick={() => onSelectConversation(item)}
                      className={cn(
                        'focus-ring flex w-full items-start gap-3 rounded-xl py-2 pl-2.5 pr-9 text-left transition-colors',
                        active ? 'bg-surface shadow-soft' : 'hover:bg-surface-3/70',
                      )}
                    >
                      <span className="mt-0.5 grid h-8 w-8 shrink-0 place-items-center rounded-full bg-surface-3 text-muted">
                        <MessageSquareText size={14} />
                      </span>
                      <span className="min-w-0 flex-1">
                        <span className="flex items-baseline justify-between gap-2">
                          <span className="truncate text-sm font-medium text-ink">{item.companionName}</span>
                          <span className="shrink-0 text-[11px] text-muted">{formatRelative(item.lastMessageAt ?? item.createdAt)}</span>
                        </span>
                        <span className="block truncate text-xs text-muted">{previewText(item.lastMessage ?? '') || 'New conversation'}</span>
                      </span>
                    </button>

                    <button
                      type="button"
                      aria-label={`Delete conversation with ${item.companionName}`}
                      onClick={() => onDeleteConversation(item)}
                      className="focus-ring absolute right-1.5 top-1/2 grid h-7 w-7 -translate-y-1/2 place-items-center rounded-lg text-muted opacity-0 transition-opacity duration-150 group-hover/row:opacity-100 focus-visible:opacity-100 hover:bg-danger-soft hover:text-danger [@media(hover:none)]:opacity-100"
                    >
                      <Trash2 size={13} />
                    </button>
                  </li>
                )
              })}
            </ul>
          )}
        </nav>

        <div className="space-y-0.5 border-t border-line p-3">
          <ThemePicker state={themeState} />
          <button
            type="button"
            onClick={onSignOut}
            className="focus-ring flex w-full items-center gap-2.5 rounded-xl px-3 py-2 text-sm text-ink-2 transition-colors hover:bg-surface-3/70 hover:text-ink"
          >
            <LogOut size={16} className="text-muted" /> Sign out
          </button>
        </div>
      </aside>
    </>
  )
}

function SectionLabel({ children, className }: { children: string; className?: string }) {
  return <p className={cn('mb-1.5 px-3 text-[11px] font-semibold uppercase tracking-[0.14em] text-muted', className)}>{children}</p>
}

function SkeletonRows({ count }: { count: number }) {
  return (
    <div className="space-y-1.5 px-2.5 py-1">
      {Array.from({ length: count }).map((_, index) => (
        <div key={index} className="h-10 animate-pulse rounded-xl bg-surface-3/70" />
      ))}
    </div>
  )
}
