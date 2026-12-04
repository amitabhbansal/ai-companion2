import Markdown from 'react-markdown'
import remarkGfm from 'remark-gfm'

// Assistant replies only; user text stays plain. Raw HTML in the source is escaped by react-markdown.
export function MarkdownContent({ content }: { content: string }) {
  return (
    <div className="md">
      <Markdown
        remarkPlugins={[remarkGfm]}
        components={{
          a: ({ href, children }) => (
            <a href={href} target="_blank" rel="noopener noreferrer">
              {children}
            </a>
          ),
        }}
      >
        {content}
      </Markdown>
    </div>
  )
}
