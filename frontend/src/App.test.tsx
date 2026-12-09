import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest'
import { act, cleanup, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import App from './App'
import { api, ApiError } from './api/client'
import { setSession } from './api/session'
import type { Companion, Conversation, ConversationListItem } from './types/api'

vi.mock('./api/session', () => ({
  getSession: () => ({ accessToken: 'test-token', refreshToken: 'test-refresh' }),
  subscribeToSession: () => () => {},
  setSession: vi.fn(),
  sessionFrom: vi.fn(),
}))

vi.mock('./api/client', async (importOriginal) => {
  const original = await importOriginal<typeof import('./api/client')>()
  return {
    ...original,
    api: { ...original.api, getCompanions: vi.fn(), getConversations: vi.fn(), getConversation: vi.fn(), chatStream: vi.fn() },
  }
})

function deferred<T>() {
  let resolve!: (value: T) => void
  let reject!: (reason: unknown) => void
  const promise = new Promise<T>((yes, no) => { resolve = yes; reject = no })
  return { promise, resolve, reject }
}

const companion: Companion = {
  id: 'companion', name: 'QA Companion', relationshipType: 'mentor', personality: 'Helpful', communicationStyle: 'Brief', createdAt: '2020-01-01T00:00:00Z',
}
const chat = (id: string, useCompanionMemory: boolean): Conversation => ({
  id, companionId: companion.id, companionName: companion.name, useCompanionMemory,
  messages: [{ id: `message-${id}`, role: 2, content: `Transcript ${id}`, createdAt: '2020-01-01T00:00:00Z' }],
})
const items: ConversationListItem[] = ['A', 'B'].map(id => ({
  id, companionId: companion.id, companionName: companion.name, lastMessage: `Preview ${id}`,
  lastMessageAt: '2020-01-01T00:00:00Z', createdAt: '2020-01-01T00:00:00Z',
}))
const profileToggle = () => screen.getByRole('checkbox', { name: /Use companion profile/ }) as HTMLInputElement

beforeAll(() => {
  Object.defineProperty(Element.prototype, 'scrollIntoView', { configurable: true, value: vi.fn() })
  Object.defineProperty(window, 'matchMedia', { configurable: true, value: () => ({ matches: false, addEventListener() {}, removeEventListener() {} }) })
})
beforeEach(() => {
  vi.resetAllMocks()
  localStorage.clear()
  vi.mocked(api.getCompanions).mockResolvedValue([companion])
  vi.mocked(api.getConversations).mockResolvedValue(items)
  vi.mocked(api.chatStream).mockResolvedValue(undefined)
})
afterEach(cleanup)

describe('conversation request ownership', () => {
  it('ignores late A success so transcript, profile toggle and next send stay on B', async () => {
    const user = userEvent.setup()
    const a = deferred<Conversation>()
    vi.mocked(api.getConversation).mockImplementation(id => id === 'A' ? a.promise : Promise.resolve(chat('B', false)))
    render(<App />)
    await user.click(await screen.findByRole('button', { name: /Preview A/ }))
    await user.click(screen.getByRole('button', { name: /Preview B/ }))
    await screen.findByText('Transcript B')
    expect(profileToggle().checked).toBe(false)

    await act(async () => a.resolve(chat('A', true)))
    expect(screen.queryByText('Transcript A')).toBeNull()
    expect(screen.getByText('Transcript B')).toBeTruthy()
    expect(profileToggle().checked).toBe(false)
    expect(screen.queryByRole('alert')).toBeNull()
    await user.type(screen.getByRole('textbox', { name: 'Message' }), 'Continue B')
    await user.click(screen.getByRole('button', { name: 'Send message' }))
    await waitFor(() => expect(api.chatStream).toHaveBeenCalled())
    expect(vi.mocked(api.chatStream).mock.calls[0][0]).toEqual({ conversationId: 'B', message: 'Continue B', useCompanionMemory: false })
  })

  it.each([404, 401])('ignores stale A error (%s) and does not clear B loading or sign out', async status => {
    const user = userEvent.setup()
    const a = deferred<Conversation>()
    const b = deferred<Conversation>()
    vi.mocked(api.getConversation).mockImplementation(id => id === 'A' ? a.promise : b.promise)
    render(<App />)
    await user.click(await screen.findByRole('button', { name: /Preview A/ }))
    await user.click(screen.getByRole('button', { name: /Preview B/ }))
    const input = screen.getByRole('textbox', { name: 'Message' }) as HTMLTextAreaElement
    expect(input.disabled).toBe(true)

    await act(async () => a.reject(new ApiError('Late A failed', status)))
    expect(screen.queryByRole('alert')).toBeNull()
    expect(setSession).not.toHaveBeenCalled()
    expect(input.disabled).toBe(true)
    await act(async () => b.resolve(chat('B', false)))
    expect(screen.getByText('Transcript B')).toBeTruthy()
    expect(profileToggle().checked).toBe(false)
    expect(input.disabled).toBe(false)
  })

  it('keeps B loading when A succeeds first, then displays B with its own toggle', async () => {
    const user = userEvent.setup()
    const a = deferred<Conversation>()
    const b = deferred<Conversation>()
    vi.mocked(api.getConversation).mockImplementation(id => id === 'A' ? a.promise : b.promise)
    render(<App />)
    await user.click(await screen.findByRole('button', { name: /Preview A/ }))
    await user.click(screen.getByRole('button', { name: /Preview B/ }))
    await act(async () => a.resolve(chat('A', true)))
    expect(screen.queryByText('Transcript A')).toBeNull()
    expect((screen.getByRole('textbox', { name: 'Message' }) as HTMLTextAreaElement).disabled).toBe(true)
    await act(async () => b.resolve(chat('B', false)))
    expect(screen.getByText('Transcript B')).toBeTruthy()
    expect(profileToggle().checked).toBe(false)
  })

  it('resets loading when a pending conversation is replaced by a new companion chat', async () => {
    const user = userEvent.setup()
    const a = deferred<Conversation>()
    vi.mocked(api.getConversation).mockReturnValue(a.promise)
    render(<App />)
    await user.click(await screen.findByRole('button', { name: /Preview A/ }))
    await user.click(screen.getByRole('button', { name: /^QA Companion.*mentor$/ }))
    expect((screen.getByRole('textbox', { name: 'Message' }) as HTMLTextAreaElement).disabled).toBe(false)
    await act(async () => a.resolve(chat('A', false)))
    expect(screen.queryByText('Transcript A')).toBeNull()
    expect(profileToggle().checked).toBe(true)
    await user.type(screen.getByRole('textbox', { name: 'Message' }), 'New chat')
    await user.click(screen.getByRole('button', { name: 'Send message' }))
    expect(vi.mocked(api.chatStream).mock.calls[0][0]).toEqual({ companionId: companion.id, message: 'New chat', useCompanionMemory: true })
  })
})
