import { useEffect, useRef, useState } from 'react'
import { ArrowDown, Menu, PenSquare } from 'lucide-react'
import type { Companion, Conversation } from '../../types/api'
import { CompanionAvatar } from '../../components/ui/avatar'
import { ErrorNotice } from '../../components/ui/notice'
import { Composer } from './Composer'
import { MessageBubble, ThinkingBubble } from './MessageBubble'
import { MemoryPanel } from './MemoryPanel'

interface Props {
  companion: Companion
  conversation: Conversation | null
  session: number
  pending: boolean
  loadingConversation: boolean
  error: string | null
  onOpenMenu: () => void
  onNewChat: () => void
  onSend: (message: string) => Promise<void>
  onStop: () => void
  useCompanionMemory: boolean
  onUseCompanionMemory: (value: boolean) => void
  onOpenSource: (id: string) => void
}

const starters = ['Tell me a little about yourself', "I've had a long day", 'Help me think something through', "Let's just talk"]

export function ChatView({ companion, conversation, session, pending, loadingConversation, error, onOpenMenu, onNewChat, onSend, onStop, useCompanionMemory, onUseCompanionMemory, onOpenSource }: Props) {
  const [memoryOpen, setMemoryOpen] = useState(false)
  const [draft, setDraft] = useState('')
  const [showJump, setShowJump] = useState(false)
  const scrollRef = useRef<HTMLDivElement>(null)
  const endRef = useRef<HTMLDivElement>(null)
  // Autoscroll is only welcome while the user is parked at the bottom; scrolling up opts out.
  const followRef = useRef(true)
  const messages = conversation?.messages ?? []
  const lastMessage = messages[messages.length - 1]
  // The reply is streaming once its bubble exists but the turn has not finished.
  const streaming = pending && lastMessage?.role === 2
  const streamedLength = streaming ? lastMessage.content.length : 0

  // Mirrored into state only on change so scroll events do not re-render on every tick.
  const setFollow = (next: boolean) => {
    if (followRef.current === next) return
    followRef.current = next
    setShowJump(!next)
  }

  const scrollToEnd = (behavior: ScrollBehavior) => endRef.current?.scrollIntoView({ behavior, block: 'end' })

  useEffect(() => {
    if (!followRef.current) return
    // Smooth scrolling per token reads as jitter, so snap while tokens arrive.
    scrollToEnd(streaming ? 'auto' : 'smooth')
  }, [messages.length, pending, streaming, streamedLength])

  useEffect(() => {
    setFollow(true)
  }, [session])

  const handleScroll = () => {
    const element = scrollRef.current
    if (!element) return
    setFollow(element.scrollHeight - element.scrollTop - element.clientHeight < 64)
  }

  const jumpToLatest = () => {
    setFollow(true)
    scrollToEnd('smooth')
  }

  const submit = async () => {
    const message = draft.trim()
    if (!message || pending) return
    setDraft('')
    // Sending is an explicit request to see the latest.
    setFollow(true)
    await onSend(message)
  }

  return (
    <div className="flex h-full flex-col">
      <header className="flex h-16 shrink-0 items-center gap-3 border-b border-line bg-canvas/85 px-3 backdrop-blur sm:px-6">
        <button
          type="button"
          aria-label="Open navigation"
          onClick={onOpenMenu}
          className="focus-ring grid h-10 w-10 place-items-center rounded-lg text-ink-2 hover:bg-surface-2 md:hidden"
        >
          <Menu size={20} />
        </button>
        <CompanionAvatar name={companion.name} size="md" />
        <div className="min-w-0 flex-1">
          <h1 className="truncate text-[15px] font-semibold leading-tight text-ink">{companion.name}</h1>
          <p className="truncate text-xs text-muted">{companion.relationshipType}</p>
        </div>
        {conversation && (
          <button
            type="button"
            onClick={onNewChat}
            className="focus-ring inline-flex h-9 items-center gap-1.5 rounded-lg px-2.5 text-sm text-ink-2 transition-colors hover:bg-surface-2 hover:text-ink"
          >
            <PenSquare size={16} />
            <span className="hidden sm:inline">New chat</span>
          </button>
        )}
        <button onClick={() => setMemoryOpen(true)} className="focus-ring rounded-lg px-2.5 py-2 text-sm hover:bg-surface-2">Memories</button>
      </header>

      <div key={session} ref={scrollRef} onScroll={handleScroll} className="scroll-area flex-1 overflow-y-auto">
        <div className="mx-auto flex min-h-full w-full max-w-3xl flex-col px-4 py-6 sm:px-6">
          {loadingConversation ? (
            <div className="space-y-4 pt-4">
              <div className="h-12 w-2/3 animate-pulse rounded-2xl bg-surface-2" />
              <div className="ml-auto h-10 w-1/2 animate-pulse rounded-2xl bg-surface-3/70" />
              <div className="h-16 w-3/4 animate-pulse rounded-2xl bg-surface-2" />
            </div>
          ) : messages.length === 0 ? (
            <div className="flex flex-1 flex-col items-center justify-center py-10 text-center animate-scale-in">
              <CompanionAvatar name={companion.name} size="xl" />
              <h2 className="mt-5 font-display text-[28px] font-medium tracking-tight text-ink">Say hello to {companion.name}</h2>
              <p className="mt-2 max-w-sm text-[15px] leading-relaxed text-muted">{companion.personality}</p>
              <div className="stagger mt-8 flex flex-wrap justify-center gap-2">
                {starters.map((starter) => (
                  <button
                    key={starter}
                    type="button"
                    onClick={() => setDraft(starter)}
                    className="focus-ring rounded-full border border-line bg-surface px-3.5 py-1.5 text-sm text-ink-2 transition-[background-color,border-color,transform] duration-150 hover:border-line-strong hover:bg-surface-2 active:scale-[0.98]"
                  >
                    {starter}
                  </button>
                ))}
              </div>
            </div>
          ) : (
            <div className="space-y-3">
              {messages.map((message, index) => (
                <MessageBubble
                  key={message.id}
                  message={message}
                  companionName={companion.name}
                  showAvatar={messages[index + 1]?.role !== message.role}
                  streaming={streaming && index === messages.length - 1}
                />
              ))}
              {pending && !streaming && <ThinkingBubble companionName={companion.name} />}
            </div>
          )}
          {error && <ErrorNotice message={error} className="mt-6" />}
          <div ref={endRef} className="h-px" />
        </div>
      </div>

      {/* Zero-height layer so the button floats just above the composer without affecting layout. */}
      <div className="pointer-events-none relative z-10 h-0">
        {showJump && messages.length > 0 && (
          <button
            type="button"
            aria-label="Jump to latest message"
            onClick={jumpToLatest}
            className="focus-ring pointer-events-auto absolute bottom-3 left-1/2 grid h-9 w-9 -translate-x-1/2 place-items-center rounded-full border border-line bg-surface text-ink-2 shadow-float transition-[background-color,border-color,transform] duration-150 animate-fade-up hover:border-line-strong hover:bg-surface-2 hover:text-ink active:scale-95"
          >
            <ArrowDown size={16} />
          </button>
        )}
      </div>

      <label className="mx-auto flex w-full max-w-3xl items-center gap-2 px-5 pt-2 text-xs text-muted">
        <input type="checkbox" checked={useCompanionMemory} disabled={pending || loadingConversation} onChange={e => onUseCompanionMemory(e.target.checked)} />
        Use companion profile in this chat (applies on your next message)
      </label>
      <Composer
        value={draft}
        disabled={loadingConversation}
        busy={pending}
        placeholder={`Message ${companion.name}`}
        onChange={setDraft}
        onSubmit={() => void submit()}
        onStop={onStop}
      />
      {memoryOpen && <MemoryPanel companionId={companion.id} conversationId={conversation?.id || undefined} onClose={() => setMemoryOpen(false)} onOpenSource={onOpenSource} />}
    </div>
  )
}
