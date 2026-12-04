import { ArrowRight, Pencil, Plus, Sparkle, Trash2 } from 'lucide-react'
import type { Companion } from '../../types/api'
import { CompanionAvatar } from '../../components/ui/avatar'
import { Button } from '../../components/ui/button'
import { ErrorNotice } from '../../components/ui/notice'
import { PageHeader } from '../../layouts/PageHeader'

interface Props {
  companions: Companion[]
  loading: boolean
  error: string | null
  onOpenMenu: () => void
  onCreate: () => void
  onSelect: (companion: Companion) => void
  onEdit: (companion: Companion) => void
  onDelete: (companion: Companion) => void
}

export function CompanionsPage({ companions, loading, error, onOpenMenu, onCreate, onSelect, onEdit, onDelete }: Props) {
  return (
    <div className="flex h-full flex-col">
      <PageHeader onOpenMenu={onOpenMenu} title="Companions" />
      <div className="scroll-area flex-1 overflow-y-auto">
        <div className="mx-auto w-full max-w-4xl px-5 py-8 sm:px-8 md:py-12">
          <div className="flex flex-wrap items-end justify-between gap-4 animate-fade-up">
            <div>
              <h1 className="font-display text-[32px] font-medium tracking-tight text-ink sm:text-[38px]">Your companions</h1>
              <p className="mt-1.5 text-[15px] text-muted">Everyone you have created, ready to pick up the conversation.</p>
            </div>
            {companions.length > 0 && (
              <Button onClick={onCreate}>
                <Plus size={16} /> New companion
              </Button>
            )}
          </div>

          {error && <ErrorNotice message={error} className="mt-6" />}

          {loading ? (
            <div className="mt-8 grid gap-3 lg:grid-cols-2">
              {Array.from({ length: 4 }).map((_, index) => (
                <div key={index} className="h-36 animate-pulse rounded-2xl border border-line bg-surface-2/60" />
              ))}
            </div>
          ) : companions.length === 0 ? (
            <div className="mt-10 rounded-2xl border border-dashed border-line-strong bg-surface/60 px-6 py-14 text-center animate-fade-up">
              <span className="mx-auto grid h-12 w-12 place-items-center rounded-full bg-accent-soft text-accent-ink">
                <Sparkle size={20} />
              </span>
              <h2 className="mt-5 font-display text-2xl font-medium text-ink">No one here yet</h2>
              <p className="mx-auto mt-2 max-w-sm text-[15px] leading-relaxed text-muted">
                Create your first companion. Give them a name, a role in your life, and a way of speaking.
              </p>
              <Button size="lg" className="mt-7" onClick={onCreate}>
                <Plus size={17} /> Create a companion
              </Button>
            </div>
          ) : (
            <ul className="stagger mt-8 grid gap-3 lg:grid-cols-2">
              {companions.map((companion) => (
                <li key={companion.id} className="group/card relative">
                  <button
                    type="button"
                    onClick={() => onSelect(companion)}
                    className="focus-ring group flex h-full w-full flex-col rounded-2xl border border-line bg-surface p-5 text-left transition-[transform,box-shadow,border-color] duration-200 hover:-translate-y-0.5 hover:border-line-strong hover:shadow-soft"
                  >
                    <div className="flex items-center gap-3.5">
                      <CompanionAvatar name={companion.name} size="lg" />
                      <div className="min-w-0">
                        <h3 className="truncate text-[17px] font-semibold text-ink">{companion.name}</h3>
                        <p className="truncate text-sm text-muted">{companion.relationshipType}</p>
                      </div>
                    </div>
                    <p className="mt-4 line-clamp-2 text-sm leading-relaxed text-ink-2">{companion.personality}</p>
                    <span className="mt-auto flex items-center gap-1 pt-4 pr-16 text-sm font-medium text-accent">
                      Start talking
                      <ArrowRight size={15} className="transition-transform duration-200 group-hover:translate-x-0.5" />
                    </span>
                  </button>

                  {/* Siblings of the card button, since nesting buttons is invalid. Sat on the
                      bottom row so they never compete with the name for width. */}
                  <div className="absolute bottom-3.5 right-3 flex gap-0.5 opacity-0 transition-opacity duration-150 group-hover/card:opacity-100 focus-within:opacity-100 [@media(hover:none)]:opacity-100">
                    <button
                      type="button"
                      aria-label={`Edit ${companion.name}`}
                      onClick={() => onEdit(companion)}
                      className="focus-ring grid h-8 w-8 place-items-center rounded-lg text-muted transition-colors hover:bg-surface-2 hover:text-ink"
                    >
                      <Pencil size={15} />
                    </button>
                    <button
                      type="button"
                      aria-label={`Delete ${companion.name}`}
                      onClick={() => onDelete(companion)}
                      className="focus-ring grid h-8 w-8 place-items-center rounded-lg text-muted transition-colors hover:bg-danger-soft hover:text-danger"
                    >
                      <Trash2 size={15} />
                    </button>
                  </div>
                </li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </div>
  )
}
