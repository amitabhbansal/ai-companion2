import { useEffect, useRef, useState } from 'react'
import { api, ApiError } from './api/client'
import { getSession, sessionFrom, setSession, subscribeToSession } from './api/session'
import type { Companion, Conversation, ConversationListItem, CreateCompanionRequest, Message } from './types/api'
import { AuthPage, type AuthMode } from './features/auth/AuthPage'
import { CompanionsPage } from './features/companions/CompanionsPage'
import { CompanionFormPage } from './features/companions/CompanionFormPage'
import { ChatView } from './features/chat/ChatView'
import { ConfirmDialog } from './components/ui/confirm-dialog'
import { useTheme } from './hooks/useTheme'
import { Sidebar } from './layouts/Sidebar'

type Screen = 'companions' | 'form' | 'chat'

// Grows the streaming reply in place, appending it first if this is the opening chunk.
const appendDelta = (conversation: Conversation, replyId: string, text: string): Conversation => {
  const last = conversation.messages[conversation.messages.length - 1]
  if (last?.id === replyId) {
    return { ...conversation, messages: [...conversation.messages.slice(0, -1), { ...last, content: last.content + text }] }
  }
  const reply: Message = { id: replyId, role: 2, content: text, createdAt: new Date().toISOString() }
  return { ...conversation, messages: [...conversation.messages, reply] }
}

function App() {
  const themeState = useTheme()
  const [token, setToken] = useState(() => getSession()?.accessToken ?? null)
  const [screen, setScreen] = useState<Screen>('companions')
  const [sidebarOpen, setSidebarOpen] = useState(false)
  const [companions, setCompanions] = useState<Companion[]>([])
  const [conversations, setConversations] = useState<ConversationListItem[]>([])
  const [selectedCompanion, setSelectedCompanion] = useState<Companion | null>(null)
  const [editingCompanion, setEditingCompanion] = useState<Companion | null>(null)
  const [deletingCompanion, setDeletingCompanion] = useState<Companion | null>(null)
  const [deletingConversation, setDeletingConversation] = useState<ConversationListItem | null>(null)
  const [conversation, setConversation] = useState<Conversation | null>(null)
  const [useCompanionMemory, setUseCompanionMemory] = useState(true)
  // A chat session is one open chat pane. It stays stable even when a new conversation gets its id mid-stream.
  const sessionRef = useRef(0)
  const [chatSession, setChatSession] = useState(0)
  const [pendingSessions, setPendingSessions] = useState<Set<number>>(() => new Set())
  const streams = useRef(new Map<number, AbortController>())
  const [loadedToken, setLoadedToken] = useState<string | null>(null)
  const [loadingConversation, setLoadingConversation] = useState(false)
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const openSession = () => {
    sessionRef.current += 1
    setChatSession(sessionRef.current)
    setLoadingConversation(false)
  }

  const signOut = () => {
    setSession(null)
    setConversation(null)
    setSelectedCompanion(null)
    setCompanions([])
    setConversations([])
    setScreen('companions')
  }

  // The client clears the session on its own when a refresh token is rejected.
  useEffect(() => subscribeToSession((next) => setToken(next?.accessToken ?? null)), [])

  const handleError = (caught: unknown) => {
    if (caught instanceof ApiError && caught.status === 401) {
      signOut()
      setError('Your session has expired. Please sign in again.')
      return
    }
    setError(caught instanceof ApiError ? caught.message : 'Something went wrong. Please try again.')
  }

  useEffect(() => {
    if (!token) return
    const accessToken: string = token
    let cancelled = false
    Promise.all([api.getCompanions(), api.getConversations()])
      .then(([nextCompanions, nextConversations]) => {
        if (cancelled) return
        setCompanions(nextCompanions)
        setConversations(nextConversations)
      })
      .catch((caught) => { if (!cancelled) handleError(caught) })
      .finally(() => { if (!cancelled) setLoadedToken(accessToken) })
    return () => { cancelled = true }
    // handleError is stable enough for this mount-per-token fetch.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [token])

  const navigate = (next: Screen) => {
    setError(null)
    setScreen(next)
    setSidebarOpen(false)
  }

  const authenticate = async (mode: AuthMode, email: string, password: string) => {
    setSubmitting(true)
    setError(null)
    try {
      if (mode === 'register') await api.register({ email, password })
      const response = await api.login({ email, password })
      setSession(sessionFrom(response))
      setToken(response.accessToken)
    } catch (caught) {
      // A 401 here is bad credentials, not an expired session, so don't route through handleError.
      if (caught instanceof ApiError && caught.status === 401) setError('Incorrect email or password.')
      else if (caught instanceof ApiError) setError(caught.message)
      else setError('Something went wrong. Please try again.')
    } finally {
      setSubmitting(false)
    }
  }

  const openCompanion = (companion: Companion) => {
    setUseCompanionMemory(true)
    openSession()
    setSelectedCompanion(companion)
    setConversation(null)
    navigate('chat')
  }

  const openConversation = async (item: ConversationListItem) => {
    if (!token) return
    const companion = companions.find((c) => c.id === item.companionId) ?? null
    openSession()
    const requestSession = sessionRef.current
    setSelectedCompanion(companion)
    setConversation(null)
    setLoadingConversation(true)
    navigate('chat')
    try {
      const loaded = await api.getConversation(item.id)
      if (sessionRef.current !== requestSession) return
      setConversation(loaded)
      setUseCompanionMemory(loaded.useCompanionMemory ?? true)
    } catch (caught) {
      if (sessionRef.current === requestSession) handleError(caught)
    } finally {
      if (sessionRef.current === requestSession) setLoadingConversation(false)
    }
  }

  const openCompanionForm = (companion: Companion | null) => {
    setEditingCompanion(companion)
    navigate('form')
  }

  const saveCompanion = async (body: CreateCompanionRequest) => {
    if (!token) return
    const editing = editingCompanion
    setSubmitting(true)
    setError(null)
    try {
      if (editing) {
        const updated = await api.updateCompanion(editing.id, body)
        setCompanions((items) => items.map((item) => (item.id === updated.id ? updated : item)))
        setSelectedCompanion((current) => (current?.id === updated.id ? updated : current))
        // Conversations carry a copy of the companion's name, so a rename has to be pushed into them.
        setConversations((items) =>
          items.map((item) => (item.companionId === updated.id ? { ...item, companionName: updated.name } : item)),
        )
        setConversation((current) =>
          current?.companionId === updated.id ? { ...current, companionName: updated.name } : current,
        )
        setEditingCompanion(null)
        navigate(selectedCompanion?.id === updated.id ? 'chat' : 'companions')
      } else {
        const companion = await api.createCompanion(body)
        setCompanions((items) => [...items, companion])
        openCompanion(companion)
      }
    } catch (caught) {
      handleError(caught)
    } finally {
      setSubmitting(false)
    }
  }

  const confirmDeleteCompanion = async () => {
    const companion = deletingCompanion
    if (!token || !companion) return
    setSubmitting(true)
    setError(null)
    try {
      await api.deleteCompanion(companion.id)
      setCompanions((items) => items.filter((item) => item.id !== companion.id))
      setConversations((items) => items.filter((item) => item.companionId !== companion.id))
      setDeletingCompanion(null)
      // Whatever was open belonged to the companion that just went away.
      if (selectedCompanion?.id === companion.id) {
        setSelectedCompanion(null)
        setConversation(null)
        navigate('companions')
      }
    } catch (caught) {
      setDeletingCompanion(null)
      handleError(caught)
    } finally {
      setSubmitting(false)
    }
  }

  const confirmDeleteConversation = async () => {
    const item = deletingConversation
    if (!token || !item) return
    setSubmitting(true)
    setError(null)
    try {
      await api.deleteConversation(item.id)
      setConversations((items) => items.filter((entry) => entry.id !== item.id))
      setDeletingConversation(null)
      // Leave the companion selected so the user lands on a fresh chat with them.
      if (conversation?.id === item.id) {
        openSession()
        setConversation(null)
      }
    } catch (caught) {
      setDeletingConversation(null)
      handleError(caught)
    } finally {
      setSubmitting(false)
    }
  }

  // The server keeps generating for a moment after the hang-up, so its copy is the longer, truthful one.
  const resyncStoppedTurn = async (conversationId: string, requestSession: number) => {
    await new Promise((resolve) => setTimeout(resolve, 400))
    try {
      const fresh = await api.getConversation(conversationId)
      // Losing this race just leaves the streamed text in place, which is what the user already saw.
      if (sessionRef.current === requestSession) setConversation(fresh)
    } catch {
      // Not worth surfacing; the reply is already on screen.
    }
  }

  const sendMessage = async (message: string) => {
    if (!token || !selectedCompanion) return
    const companion = selectedCompanion
    const requestConversationId = conversation?.id || undefined
    const requestSession = sessionRef.current
    const optimistic: Message = { id: crypto.randomUUID(), role: 1, content: message, createdAt: new Date().toISOString() }
    const replyId = crypto.randomUUID()
    const controller = new AbortController()
    streams.current.set(requestSession, controller)

    setError(null)
    setPendingSessions((sessions) => new Set(sessions).add(requestSession))
    setConversation((current) =>
      current
        ? { ...current, messages: [...current.messages, optimistic], useCompanionMemory }
        : { id: '', companionId: companion.id, companionName: companion.name, messages: [optimistic], useCompanionMemory },
    )

    // Only apply to the session that made the request; the user may have switched chats meanwhile.
    const updateSession = (apply: (current: Conversation) => Conversation) =>
      setConversation((current) => (current && sessionRef.current === requestSession ? apply(current) : current))

    let activeConversationId = requestConversationId

    try {
      await api.chatStream(
        requestConversationId ? { conversationId: requestConversationId, message, useCompanionMemory } : { companionId: companion.id, message, useCompanionMemory },
        {
          // Adopting the id early means a stopped turn still knows which conversation it belongs to.
          onStart: (conversationId) => {
            activeConversationId = conversationId
            updateSession((current) => ({ ...current, id: conversationId }))
          },
          onDelta: (text) => updateSession((current) => appendDelta(current, replyId, text)),
        },
        controller.signal,
      )
      if (controller.signal.aborted && activeConversationId) await resyncStoppedTurn(activeConversationId, requestSession)
      void api.getConversations().then(setConversations).catch(handleError)
    } catch (caught) {
      updateSession((current) => ({
        ...current,
        messages: current.messages.filter((item) => item.id !== optimistic.id && item.id !== replyId),
      }))
      handleError(caught)
    } finally {
      streams.current.delete(requestSession)
      setPendingSessions((sessions) => {
        const next = new Set(sessions)
        next.delete(requestSession)
        return next
      })
    }
  }

  const stopGenerating = () => streams.current.get(sessionRef.current)?.abort()

  if (!token) return <AuthPage loading={submitting} error={error} themeState={themeState} onSubmit={(mode, email, password) => void authenticate(mode, email, password)} onModeChange={() => setError(null)} />

  const openMenu = () => setSidebarOpen(true)
  const loadingData = loadedToken !== token
  const activeScreen: Screen = screen === 'chat' && !selectedCompanion ? 'companions' : screen

  return (
    <div className="app-bg flex h-dvh overflow-hidden text-ink">
      <Sidebar
        open={sidebarOpen}
        loading={loadingData}
        themeState={themeState}
        companions={companions}
        conversations={conversations}
        activeCompanionId={activeScreen === 'chat' ? selectedCompanion?.id ?? null : null}
        activeConversationId={activeScreen === 'chat' ? conversation?.id || null : null}
        companionsViewActive={activeScreen === 'companions'}
        onClose={() => setSidebarOpen(false)}
        onNewCompanion={() => openCompanionForm(null)}
        onOpenCompanions={() => navigate('companions')}
        onSelectCompanion={openCompanion}
        onEditCompanion={openCompanionForm}
        onDeleteCompanion={setDeletingCompanion}
        onSelectConversation={(item) => void openConversation(item)}
        onDeleteConversation={setDeletingConversation}
        onSignOut={signOut}
      />
      <main className="min-w-0 flex-1 animate-fade-in" key={activeScreen}>
        {activeScreen === 'form' ? (
          <CompanionFormPage
            key={editingCompanion?.id ?? 'new'}
            companion={editingCompanion}
            loading={submitting}
            error={error}
            canGoBack={companions.length > 0}
            onOpenMenu={openMenu}
            onBack={() => navigate(selectedCompanion ? 'chat' : 'companions')}
            onSubmit={(body) => void saveCompanion(body)}
          />
        ) : activeScreen === 'chat' && selectedCompanion ? (
          <ChatView
            key={chatSession}
            companion={selectedCompanion}
            conversation={conversation}
            session={chatSession}
            pending={pendingSessions.has(chatSession)}
            loadingConversation={loadingConversation}
            error={error}
            onOpenMenu={openMenu}
            onNewChat={() => { openSession(); setConversation(null); setUseCompanionMemory(true); setError(null) }}
            useCompanionMemory={useCompanionMemory}
            onUseCompanionMemory={setUseCompanionMemory}
            onOpenSource={id => { const source = conversations.find(c => c.id === id); if (source) void openConversation(source); else setError('Source chat is no longer available. Refresh the conversation list.') }}
            onSend={sendMessage}
            onStop={stopGenerating}
          />
        ) : (
          <CompanionsPage
            companions={companions}
            loading={loadingData}
            error={error}
            onOpenMenu={openMenu}
            onCreate={() => openCompanionForm(null)}
            onSelect={openCompanion}
            onEdit={openCompanionForm}
            onDelete={setDeletingCompanion}
          />
        )}
      </main>

      {deletingCompanion && (
        <ConfirmDialog
          title={`Delete ${deletingCompanion.name}?`}
          message="Every conversation you have had with them will be deleted too. This cannot be undone."
          confirmLabel="Delete"
          loading={submitting}
          onConfirm={() => void confirmDeleteCompanion()}
          onCancel={() => setDeletingCompanion(null)}
        />
      )}

      {deletingConversation && (
        <ConfirmDialog
          title="Delete this conversation?"
          message={`The whole chat with ${deletingConversation.companionName} will be deleted. ${deletingConversation.companionName} stays.`}
          confirmLabel="Delete"
          loading={submitting}
          onConfirm={() => void confirmDeleteConversation()}
          onCancel={() => setDeletingConversation(null)}
        />
      )}
    </div>
  )
}

export default App
