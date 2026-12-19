import { GoogleLogin } from '@react-oauth/google'
import { useState, type FormEvent } from 'react'
import { messageOf, request } from './api.ts'
import { Alert, Icon, Logo, LogoMark, Spinner, type User } from './ui.tsx'
import { btn } from './styles.ts'

type Mode = 'login' | 'register'

const field =
  'h-11 w-full rounded-[10px] border border-slate-300 bg-white px-3.5 text-[15px] text-ink placeholder:text-slate-400 focus:border-brand focus:ring-3 focus:ring-brand/15 focus:outline-none'

export default function LoginPage({
  googleEnabled,
  onSignedIn,
  onGoogleToken,
  initialError,
}: {
  googleEnabled: boolean
  onSignedIn: (user: User) => void
  onGoogleToken: (idToken: string | undefined) => Promise<void>
  initialError: string | null
}) {
  const [mode, setMode] = useState<Mode>('login')
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [showPassword, setShowPassword] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(initialError)

  const isLogin = mode === 'login'

  async function submit(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const response = await request(isLogin ? '/api/auth/login' : '/api/auth/register', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(isLogin ? { email, password } : { name, email, password }),
      })
      onSignedIn(await response.json())
    } catch (err) {
      const status = (err as { status?: number }).status
      if (status === 404) setError('Email sign-in isn’t available on the server yet. Use Google for now.')
      else if (status === 401) setError('That email and password don’t match.')
      else setError(messageOf(err))
      setBusy(false)
    }
  }

  function switchMode() {
    setMode(isLogin ? 'register' : 'login')
    setError(null)
  }

  return (
    <div className="flex min-h-screen flex-col bg-canvas">
      <header className="px-6 py-6 sm:px-10">
        <Logo />
      </header>
      <main className="flex flex-1 items-center justify-center px-5 pt-6 pb-16">
        <div className="w-full max-w-[400px] rounded-2xl border border-line bg-white px-7 pt-9 pb-8 shadow-[0_1px_2px_rgba(15,23,42,0.04),0_8px_24px_rgba(15,23,42,0.05)] sm:px-9">
          <div className="flex flex-col items-center text-center">
            <LogoMark size={44} className="mb-5" />
            <h1 className="text-[26px] font-bold tracking-[-0.03em]">
              {isLogin ? 'Welcome back' : 'Create your account'}
            </h1>
            <p className="mt-2 text-sm text-muted">
              {isLogin ? 'Log in to continue practicing.' : 'Start practicing interviews in minutes.'}
            </p>
          </div>

          <form onSubmit={submit} className="mt-7 flex flex-col gap-3.5">
            {!isLogin && (
              <label className="flex flex-col gap-1.5 text-[13px] font-semibold">
                Full name
                <input
                  required
                  autoComplete="name"
                  maxLength={100}
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                  className={field}
                />
              </label>
            )}
            <label className="flex flex-col gap-1.5 text-[13px] font-semibold">
              Email
              <input
                required
                type="email"
                autoComplete="email"
                placeholder="you@example.com"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
                className={field}
              />
            </label>
            <div className="flex flex-col gap-1.5">
              <label htmlFor="password" className="text-[13px] font-semibold">
                Password
              </label>
              <div className="relative">
                <input
                  id="password"
                  required
                  type={showPassword ? 'text' : 'password'}
                  autoComplete={isLogin ? 'current-password' : 'new-password'}
                  minLength={isLogin ? undefined : 12}
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  className={`${field} pr-11`}
                />
                <button
                  type="button"
                  aria-label={showPassword ? 'Hide password' : 'Show password'}
                  onClick={() => setShowPassword((s) => !s)}
                  className="absolute top-1/2 right-1.5 flex size-8 -translate-y-1/2 cursor-pointer items-center justify-center rounded-md text-muted hover:text-ink"
                >
                  <Icon name={showPassword ? 'eyeOff' : 'eye'} className="size-[18px]" />
                </button>
              </div>
              {!isLogin && <p className="text-xs text-muted">At least 12 characters.</p>}
            </div>

            {error && <Alert>{error}</Alert>}

            <button type="submit" disabled={busy} className={`${btn.primary} mt-1 w-full`}>
              {busy && <Spinner className="size-4 border-white/40 border-t-white" />}
              {isLogin ? 'Log in' : 'Create account'}
            </button>
          </form>

          {googleEnabled && (
            <>
              <div className="my-5 flex items-center gap-3 text-xs text-slate-400">
                <span className="h-px flex-1 bg-line" />
                or
                <span className="h-px flex-1 bg-line" />
              </div>
              <div className="flex justify-center">
                <GoogleLogin
                  onSuccess={({ credential }) => onGoogleToken(credential)}
                  onError={() => setError('Google sign-in failed. Please try again.')}
                  theme="outline"
                  shape="pill"
                  size="large"
                  text="continue_with"
                  width="326"
                />
              </div>
            </>
          )}

          <p className="mt-6 text-center text-sm text-muted">
            {isLogin ? 'New here?' : 'Already have an account?'}{' '}
            <button type="button" onClick={switchMode} className="cursor-pointer font-semibold text-brand hover:text-brand-hover">
              {isLogin ? 'Create an account' : 'Log in'}
            </button>
          </p>
        </div>
      </main>
      <footer className="flex flex-wrap justify-center gap-x-6 gap-y-1 px-6 pb-7 text-[13px] text-muted">
        <span>Resume analysis</span>
        <span aria-hidden="true">·</span>
        <span>10 tailored questions</span>
        <span aria-hidden="true">·</span>
        <span>Instant feedback</span>
      </footer>
    </div>
  )
}
