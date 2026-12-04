import { useState } from 'react'
import type { FormEvent } from 'react'
import { Brand } from '../../components/Brand'
import { ThemePicker } from '../../components/ThemePicker'
import { Button } from '../../components/ui/button'
import { Input, Label } from '../../components/ui/field'
import { ErrorNotice } from '../../components/ui/notice'
import type { ThemeState } from '../../hooks/useTheme'

export type AuthMode = 'login' | 'register'

interface Props {
  loading: boolean
  error: string | null
  themeState: ThemeState
  onSubmit: (mode: AuthMode, email: string, password: string) => void
  onModeChange: () => void
}

export function AuthPage({ loading, error, themeState, onSubmit, onModeChange }: Props) {
  const [mode, setMode] = useState<AuthMode>('login')
  const registering = mode === 'register'

  const switchMode = () => {
    setMode(registering ? 'login' : 'register')
    onModeChange()
  }

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const data = new FormData(event.currentTarget)
    onSubmit(mode, String(data.get('email')), String(data.get('password')))
  }

  return (
    <div className="app-bg relative grid min-h-dvh place-items-center px-5 py-10">
      <ThemePicker state={themeState} align="down" compact className="absolute right-4 top-4" />
      <div className="w-full max-w-[400px] animate-scale-in">
        <Brand />
        <div className="mt-10">
          <h1 className="font-display text-[34px] font-medium leading-tight tracking-tight text-ink">
            {registering ? 'Create your space' : 'Welcome back'}
          </h1>
          <p className="mt-2 text-[15px] leading-relaxed text-muted">
            {registering ? 'A quiet place for conversations that feel like yours.' : 'Pick up where you left off.'}
          </p>
        </div>

        {error && <ErrorNotice message={error} className="mt-6" />}

        <form className="mt-8 space-y-5" onSubmit={submit} key={mode}>
          <div>
            <Label htmlFor="email">Email</Label>
            <Input id="email" name="email" type="email" required autoComplete="email" autoFocus placeholder="you@example.com" />
          </div>
          <div>
            <Label htmlFor="password" hint={registering ? 'Min 6 chars, with a capital, a number and a symbol' : undefined}>
              Password
            </Label>
            <Input
              id="password"
              name="password"
              type="password"
              required
              minLength={6}
              autoComplete={registering ? 'new-password' : 'current-password'}
              placeholder={registering ? 'e.g. Sunrise42!' : '••••••••'}
            />
          </div>
          <Button type="submit" size="lg" loading={loading} className="w-full">
            {loading ? (registering ? 'Creating account' : 'Signing in') : registering ? 'Create account' : 'Sign in'}
          </Button>
        </form>

        <p className="mt-8 text-center text-sm text-muted">
          {registering ? 'Already have an account?' : 'New here?'}{' '}
          <button
            type="button"
            className="focus-ring rounded font-medium text-accent hover:text-accent-strong hover:underline"
            onClick={switchMode}
          >
            {registering ? 'Sign in' : 'Create an account'}
          </button>
        </p>
      </div>
    </div>
  )
}
