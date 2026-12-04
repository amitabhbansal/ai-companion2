import type { Message } from '../../types/api'
import { CompanionAvatar } from '../../components/ui/avatar'
import { CopyButton } from '../../components/ui/copy-button'
import { cn, formatTime } from '../../lib/utils'
import { MarkdownContent } from './MarkdownContent'

interface Props {
  message: Message
  companionName: string
  showAvatar: boolean
  streaming?: boolean
}

export function MessageBubble({ message, companionName, showAvatar, streaming = false }: Props) {
  const isUser = message.role === 1
  return (
    <div className={cn('group flex flex-col animate-fade-up', isUser ? 'items-end' : 'items-start')}>
      <div className={cn('flex items-end gap-2.5', isUser ? 'max-w-[82%] flex-row-reverse sm:max-w-[72%]' : 'max-w-[92%] sm:max-w-[85%]')}>
        {!isUser && (
          <span className="w-8 shrink-0">{showAvatar && <CompanionAvatar name={companionName} size="sm" />}</span>
        )}
        <div className={cn('bubble min-w-0', isUser ? 'bubble-user' : 'bubble-assistant')}>
          {/* The caret is appended to the source so it flows inline with the last word. */}
          {isUser ? message.content : <MarkdownContent content={streaming ? `${message.content}\u258d` : message.content} />}
        </div>
      </div>
      <div className={cn('mt-1 flex items-center gap-1 px-1', !isUser && 'ml-[42px]')}>
        <time
          dateTime={message.createdAt}
          className="text-[11px] text-muted opacity-0 transition-opacity duration-200 group-hover:opacity-100 group-focus-within:opacity-100"
        >
          {formatTime(message.createdAt)}
        </time>
        {/* Always visible on assistant replies; it is the primary action, like other chat apps. */}
        {!isUser && !streaming && <CopyButton text={message.content} className="opacity-70 group-hover:opacity-100" />}
      </div>
    </div>
  )
}

export function ThinkingBubble({ companionName }: { companionName: string }) {
  return (
    <div className="flex items-end gap-2.5 animate-fade-up" aria-live="polite" aria-label={`${companionName} is thinking`}>
      <CompanionAvatar name={companionName} size="sm" />
      <div className="bubble-thinking flex h-10 items-center gap-1.5 px-4">
        {[0, 1, 2].map((index) => (
          <span
            key={index}
            className="h-1.5 w-1.5 rounded-full bg-muted animate-dot"
            style={{ animationDelay: `${index * 160}ms` }}
          />
        ))}
      </div>
    </div>
  )
}
