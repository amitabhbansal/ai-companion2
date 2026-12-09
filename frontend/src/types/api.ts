export interface AccessTokenResponse { tokenType: string | null; accessToken: string; expiresIn: number; refreshToken: string }
export interface Credentials { email: string; password: string }
export interface Companion { id: string; name: string; relationshipType: string; personality: string; communicationStyle: string; createdAt: string }
export interface CreateCompanionRequest { name: string; relationshipType: string; personality: string; communicationStyle: string }
export interface Message { id: string; role: 0 | 1 | 2; content: string; createdAt: string }
export interface Conversation { id: string; companionId: string; companionName: string; messages: Message[]; useCompanionMemory?: boolean }
export interface ConversationListItem { id: string; companionId: string; companionName: string; lastMessage: string | null; lastMessageAt: string | null; createdAt: string }
export interface ChatRequest { conversationId?: string; companionId?: string; message: string; useCompanionMemory?: boolean }
export interface Memory { id: string; scope: 'conversation' | 'companion'; category: string; text: string; version: number; updatedAt: string; sources: { conversationId: string; messageId: string }[] }
