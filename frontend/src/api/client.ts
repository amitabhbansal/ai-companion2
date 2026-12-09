import type { AccessTokenResponse, ChatRequest, Companion, Conversation, ConversationListItem, CreateCompanionRequest, Credentials, Message, Memory } from '../types/api'
import { getSession, sessionFrom, setSession } from './session'

const baseUrl = import.meta.env.VITE_API_URL ?? ''
export class ApiError extends Error {
  readonly status: number

  constructor(message: string, status: number) {
    super(message)
    this.status = status
  }
}
interface ProblemDetails {
  message?: string
  title?: string
  detail?: string
  errors?: Record<string, string[]>
}

// ASP.NET Identity puts the useful text in `errors`; `title` is a generic "validation failed".
function describeProblem(payload: ProblemDetails | null, status: number) {
  const validation = payload?.errors ? Object.values(payload.errors).flat().filter(Boolean) : []
  if (validation.length) return validation.join(' ')
  if (payload?.message) return payload.message
  if (payload?.detail && payload.detail !== 'Failed') return payload.detail
  if (payload?.title && !/validation errors/i.test(payload.title)) return payload.title
  return `Request failed (${status})`
}

let refreshing: Promise<boolean> | null = null

async function runRefresh(): Promise<boolean> {
  const refreshToken = getSession()?.refreshToken
  if (!refreshToken) return false
  try {
    const response = await fetch(`${baseUrl}/refresh`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken }),
    })
    if (!response.ok) {
      // A rejected refresh token is unrecoverable, so drop the session rather than retrying forever.
      setSession(null)
      return false
    }
    setSession(sessionFrom((await response.json()) as AccessTokenResponse))
    return true
  } catch {
    return false
  }
}

// Concurrent 401s share one refresh so a page load does not fire several.
function refreshSession(): Promise<boolean> {
  refreshing ??= runRefresh().finally(() => {
    refreshing = null
  })
  return refreshing
}

function authHeaders(extra?: HeadersInit): HeadersInit {
  const accessToken = getSession()?.accessToken
  return { 'Content-Type': 'application/json', ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}), ...extra }
}

async function request<T>(path: string, options: RequestInit = {}, allowRetry = true): Promise<T> {
  try {
    const response = await fetch(`${baseUrl}${path}`, { ...options, headers: authHeaders(options.headers) })
    if (response.status === 401 && allowRetry && getSession() && (await refreshSession())) {
      return request<T>(path, options, false)
    }
    if (!response.ok) {
      const payload = (await response.json().catch(() => null)) as ProblemDetails | null
      throw new ApiError(describeProblem(payload, response.status), response.status)
    }
    if (response.status === 204) return undefined as T
    const text = await response.text()
    return (text ? JSON.parse(text) : undefined) as T
  } catch (error) { if (error instanceof ApiError) throw error; throw new ApiError('Unable to reach AI Companion. Check that the backend is running.', 0) }
}

export interface ChatStreamHandlers {
  onStart: (conversationId: string) => void
  onDelta: (text: string) => void
}

// The stream endpoint returns plain text for setup failures, so JSON is best-effort.
function parseProblem(text: string): ProblemDetails | null {
  if (!text) return null
  try { return JSON.parse(text) as ProblemDetails } catch { return null }
}

// Reads one `event:`/`data:` SSE frame; returns true once the `done` event arrives.
function dispatchFrame(frame: string, handlers: ChatStreamHandlers): boolean {
  let name = 'message'
  const data: string[] = []
  for (const line of frame.split('\n')) {
    if (line.startsWith('event:')) name = line.slice(6).trim()
    else if (line.startsWith('data:')) data.push(line.slice(5).replace(/^ /, ''))
  }
  if (!data.length) return false
  const payload = JSON.parse(data.join('\n'))
  if (name === 'start') handlers.onStart(payload.conversationId as string)
  else if (name === 'delta') handlers.onDelta(payload.text as string)
  else if (name === 'done') return true
  else if (name === 'error') throw new ApiError((payload.message as string) || 'The reply was interrupted.', 500)
  return false
}

async function chatStream(body: ChatRequest, handlers: ChatStreamHandlers, signal?: AbortSignal, allowRetry = true): Promise<void> {
  let response: Response
  try {
    response = await fetch(`${baseUrl}/api/chat/stream`, {
      method: 'POST',
      headers: authHeaders({ Accept: 'text/event-stream' }),
      body: JSON.stringify(body),
      signal,
    })
  } catch {
    if (signal?.aborted) return
    throw new ApiError('Unable to reach AI Companion. Check that the backend is running.', 0)
  }

  // Nothing has streamed yet, so the whole turn can safely be replayed on a fresh token.
  if (response.status === 401 && allowRetry && getSession() && (await refreshSession())) {
    return chatStream(body, handlers, signal, false)
  }

  if (!response.ok || !response.body) {
    const text = await response.text().catch(() => '')
    const payload = parseProblem(text)
    throw new ApiError(payload ? describeProblem(payload, response.status) : text || `Request failed (${response.status})`, response.status)
  }

  const reader = response.body.getReader()
  const decoder = new TextDecoder()
  let buffer = ''
  let completed = false
  try {
    for (;;) {
      const { done, value } = await reader.read()
      if (done) break
      buffer += decoder.decode(value, { stream: true })
      for (let boundary = buffer.indexOf('\n\n'); boundary !== -1; boundary = buffer.indexOf('\n\n')) {
        const frame = buffer.slice(0, boundary)
        buffer = buffer.slice(boundary + 2)
        completed = dispatchFrame(frame, handlers) || completed
      }
    }
  } catch (error) {
    // Stopping on purpose is a normal end, not a failure.
    if (signal?.aborted) return
    if (error instanceof ApiError) throw error
    throw new ApiError('The connection dropped before the reply finished.', 0)
  } finally {
    void reader.cancel().catch(() => {})
  }

  // The stream can end silently if the server dies mid-reply; `done` is the only proof it finished.
  if (!completed) throw new ApiError('The connection dropped before the reply finished.', 0)
}

// The backend stores role names; keep the existing UI's numeric role convention here.
type StoredConversation = Omit<Conversation, 'messages'> & {
  messages: Array<Omit<Message, 'role'> & { role: 'system' | 'user' | 'assistant' }>
}

function normalizeConversation(conversation: StoredConversation): Conversation {
  const roles = { system: 0, user: 1, assistant: 2 } as const
  return {
    ...conversation,
    messages: conversation.messages.map((message) => ({ ...message, role: roles[message.role] })),
  }
}

export const api = {
  register: (credentials: Credentials) => request<void>('/register', { method: 'POST', body: JSON.stringify(credentials) }),
  login: (credentials: Credentials) => request<AccessTokenResponse>('/login?useCookies=false', { method: 'POST', body: JSON.stringify(credentials) }),
  getCompanions: () => request<Companion[]>('/api/companions'),
  createCompanion: (body: CreateCompanionRequest) => request<Companion>('/api/companions', { method: 'POST', body: JSON.stringify(body) }),
  updateCompanion: (id: string, body: CreateCompanionRequest) => request<Companion>(`/api/companions/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  deleteCompanion: (id: string) => request<void>(`/api/companions/${id}`, { method: 'DELETE' }),
  getConversations: () => request<ConversationListItem[]>('/api/chat/conversations'),
  getConversation: (id: string) => request<StoredConversation>(`/api/chat/conversations/${id}`).then(normalizeConversation),
  deleteConversation: (id: string) => request<void>(`/api/chat/conversations/${id}`, { method: 'DELETE' }),
  getMemories: (companionId: string, conversationId?: string) => request<Memory[]>(`/api/companions/${companionId}/memories${conversationId ? `?conversationId=${conversationId}` : ''}`),
  editMemory: (companionId: string, memory: Memory, text: string) => request<Memory>(`/api/companions/${companionId}/memories/${memory.id}`, { method: 'PUT', body: JSON.stringify({ text, version: memory.version }) }),
  forgetMemory: (companionId: string, memory: Memory) => request<void>(`/api/companions/${companionId}/memories/${memory.id}?version=${memory.version}`, { method: 'DELETE' }),
  chatStream,
}
