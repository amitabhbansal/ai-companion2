import { useEffect, useState } from 'react'
import { X } from 'lucide-react'
import { api } from '../../api/client'
import type { Memory } from '../../types/api'
import { ConfirmDialog } from '../../components/ui/confirm-dialog'

export function MemoryPanel({ companionId, conversationId, onClose, onOpenSource }: {
  companionId: string; conversationId?: string; onClose: () => void; onOpenSource: (id: string) => void
}) {
  const [memories, setMemories] = useState<Memory[]>([])
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [editing, setEditing] = useState<string | null>(null)
  const [text, setText] = useState('')
  const [forgetting, setForgetting] = useState<Memory | null>(null)
  const [refresh, setRefresh] = useState(0)
  useEffect(() => {
    const close = (event: KeyboardEvent) => { if (event.key === 'Escape' && !forgetting) onClose() }
    window.addEventListener('keydown', close)
    return () => window.removeEventListener('keydown', close)
  }, [onClose, forgetting])
  useEffect(() => {
    let cancelled = false
    api.getMemories(companionId, conversationId)
      .then(rows => { if (!cancelled) { setMemories(rows); setError(null) } })
      .catch(err => { if (!cancelled) setError(err instanceof Error ? err.message : 'Unable to load memories.') })
      .finally(() => { if (!cancelled) setLoading(false) })
    return () => { cancelled = true }
  }, [companionId, conversationId, refresh])

  const change = async (memory: Memory, forget: boolean) => {
    setBusy(true); setError(null)
    try {
      if (forget) {
        await api.forgetMemory(companionId, memory)
        setMemories(rows => rows.filter(row => row.id !== memory.id))
        setForgetting(null)
      } else {
        const updated = await api.editMemory(companionId, memory, text)
        setMemories(rows => rows.map(row => row.id === updated.id ? updated : row))
        setEditing(null)
      }
    } catch (err) { setError(err instanceof Error ? err.message : 'Unable to update memory.'); setForgetting(null) }
    finally { setBusy(false) }
  }

  return <div className="fixed inset-0 z-40 flex items-center justify-center bg-black/45 p-3" role="presentation" onClick={e => { if (e.target === e.currentTarget) onClose() }}>
    <section role="dialog" aria-modal="true" aria-label="Memories" onClick={e => e.stopPropagation()} className="flex max-h-[85dvh] w-full max-w-2xl flex-col rounded-2xl border border-line bg-canvas p-5 shadow-float">
      <header className="mb-3 flex items-center justify-between"><h2 className="text-lg font-semibold">Memories</h2><button autoFocus onClick={onClose} className="focus-ring rounded p-2" aria-label="Close memories"><X size={20} /></button></header>
      <p className="mb-3 text-sm text-muted">Memories appear shortly after a message. Refresh to see updates. Edits are your own corrections.</p>
      <button disabled={loading || busy} className="focus-ring mb-3 self-start rounded-lg border border-line px-3 py-1 text-sm" onClick={() => { setLoading(true); setRefresh(n => n + 1) }}>Refresh</button>
      {error && <p role="alert" className="mb-3 text-sm text-red-500">{error}</p>}
      <div className="scroll-area space-y-5 overflow-y-auto">
        {(['companion', 'conversation'] as const).map(scope => <div key={scope}>
          <h3 className="font-semibold">{scope === 'companion' ? 'Companion profile' : 'This chat'}</h3>
          <p className="mb-2 text-xs text-muted">{scope === 'companion' ? 'Basic preferences shared across chats with this companion. Past chat events stay separate.' : 'Details recalled only inside this conversation.'}</p>
          {!loading && !memories.some(m => m.scope === scope) && <p className="text-sm text-muted">No memories yet.</p>}
          {memories.filter(m => m.scope === scope).map(memory => <article key={memory.id} className="mb-2 rounded-xl border border-line bg-surface p-3">
            <p className="mb-1 text-xs text-muted">{memory.category.replaceAll('_', ' ')}</p>
            {editing === memory.id ? <><textarea aria-label="Memory text" maxLength={500} value={text} onChange={e => setText(e.target.value)} className="focus-ring w-full rounded border border-line bg-canvas p-2" rows={3} /><button disabled={busy || !text.trim()} onClick={() => void change(memory, false)} className="mr-3 text-sm text-accent">Save</button><button disabled={busy} onClick={() => setEditing(null)} className="text-sm">Cancel</button></> : <><p className="whitespace-pre-wrap text-sm">{memory.text}</p><div className="mt-2 flex flex-wrap gap-3 text-xs"><button disabled={busy} onClick={() => { setEditing(memory.id); setText(memory.text) }}>Edit</button><button disabled={busy} onClick={() => setForgetting(memory)}>Forget</button>{[...new Set(memory.sources.map(s => s.conversationId))].map(id => <button key={id} onClick={() => { onClose(); onOpenSource(id) }}>Open source chat · {id.slice(0, 6)}</button>)}{!memory.sources.length && <span className="text-muted">Edited by you</span>}</div></>}
          </article>)}
        </div>)}
        {loading && <p className="text-sm text-muted">Loading memories…</p>}
      </div>
      <p className="mt-4 text-xs text-muted">Forget removes this saved memory, but keeps the chat transcript. Old chat messages may still be recalled; delete the source chat to remove those too.</p>
    </section>
    {forgetting && <ConfirmDialog title="Forget this memory?" message="This removes the saved memory and blocks its current topic key from being saved again. Your original chat messages remain." confirmLabel="Forget" loading={busy} onConfirm={() => void change(forgetting, true)} onCancel={() => setForgetting(null)} />}
  </div>
}
