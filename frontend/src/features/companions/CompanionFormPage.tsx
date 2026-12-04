import { useState } from 'react'
import type { FormEvent } from 'react'
import { ArrowLeft } from 'lucide-react'
import type { Companion, CreateCompanionRequest } from '../../types/api'
import { CompanionAvatar } from '../../components/ui/avatar'
import { Button } from '../../components/ui/button'
import { Input, Label, Textarea } from '../../components/ui/field'
import { ErrorNotice } from '../../components/ui/notice'
import { PageHeader } from '../../layouts/PageHeader'

interface Props {
  companion: Companion | null
  loading: boolean
  error: string | null
  canGoBack: boolean
  onOpenMenu: () => void
  onBack: () => void
  onSubmit: (body: CreateCompanionRequest) => void
}

const relationshipIdeas = ['Close friend', 'Mentor', 'Thinking partner', 'Older sibling', 'Study buddy']

export function CompanionFormPage({ companion, loading, error, canGoBack, onOpenMenu, onBack, onSubmit }: Props) {
  const editing = companion !== null
  const [name, setName] = useState(companion?.name ?? '')
  const [relationshipType, setRelationshipType] = useState(companion?.relationshipType ?? '')

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const data = new FormData(event.currentTarget)
    onSubmit({
      name: name.trim(),
      relationshipType: relationshipType.trim(),
      personality: String(data.get('personality')).trim(),
      communicationStyle: String(data.get('communicationStyle')).trim(),
    })
  }

  return (
    <div className="flex h-full flex-col">
      <PageHeader onOpenMenu={onOpenMenu} title={editing ? 'Edit companion' : 'New companion'} />
      <div className="scroll-area flex-1 overflow-y-auto">
        <div className="mx-auto w-full max-w-xl px-5 py-8 sm:px-8 md:py-12">
          {canGoBack && (
            <button
              type="button"
              onClick={onBack}
              className="focus-ring -ml-1 mb-6 inline-flex items-center gap-1 rounded-md px-1 text-sm text-muted transition-colors hover:text-ink"
            >
              <ArrowLeft size={15} /> Back
            </button>
          )}

          <div className="flex items-center gap-4 animate-fade-up">
            <CompanionAvatar name={name || '?'} size="xl" className="transition-colors duration-300" />
            <div>
              <h1 className="font-display text-[30px] font-medium leading-tight tracking-tight text-ink sm:text-[36px]">
                {name.trim() ? name.trim() : 'Someone new'}
              </h1>
              <p className="mt-1 text-[15px] text-muted">{relationshipType.trim() || 'Describe who they are to you.'}</p>
            </div>
          </div>

          {error && <ErrorNotice message={error} className="mt-6" />}

          <form className="mt-9 space-y-6" onSubmit={submit}>
            <div>
              <Label htmlFor="name">Name</Label>
              <Input id="name" name="name" required autoFocus maxLength={30} value={name} onChange={(e) => setName(e.target.value)} placeholder="Avery" />
            </div>

            <div>
              <Label htmlFor="relationshipType">Relationship</Label>
              <Input
                id="relationshipType"
                name="relationshipType"
                required
                maxLength={30}
                value={relationshipType}
                onChange={(e) => setRelationshipType(e.target.value)}
                placeholder="Thoughtful friend"
              />
              <div className="mt-2.5 flex flex-wrap gap-1.5">
                {relationshipIdeas.map((idea) => (
                  <button
                    key={idea}
                    type="button"
                    onClick={() => setRelationshipType(idea)}
                    className="focus-ring rounded-full border border-line bg-surface px-3 py-1 text-xs text-ink-2 transition-colors hover:border-line-strong hover:bg-surface-2"
                  >
                    {idea}
                  </button>
                ))}
              </div>
            </div>

            <div>
              <Label htmlFor="personality" hint="Who they are">
                Personality
              </Label>
              <Textarea
                id="personality"
                name="personality"
                required
                maxLength={1000}
                defaultValue={companion?.personality}
                placeholder="Warm, curious and grounded. Notices small details, a little witty, never preachy."
              />
            </div>

            <div>
              <Label htmlFor="communicationStyle" hint="How they talk">
                Communication style
              </Label>
              <Textarea
                id="communicationStyle"
                name="communicationStyle"
                required
                maxLength={1000}
                defaultValue={companion?.communicationStyle}
                className="min-h-20"
                placeholder="Conversational and clear. Asks one thoughtful follow-up question at a time."
              />
            </div>

            <div className="flex items-center gap-3 pt-2">
              <Button type="submit" size="lg" loading={loading}>
                {editing ? (loading ? 'Saving' : 'Save changes') : loading ? 'Creating' : 'Create companion'}
              </Button>
              {canGoBack && (
                <Button type="button" variant="ghost" size="lg" onClick={onBack}>
                  Cancel
                </Button>
              )}
            </div>
          </form>
        </div>
      </div>
    </div>
  )
}
