import { GoogleLogin } from '@react-oauth/google'
import { useEffect, useState, type FormEvent } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import { btn, field, minPasswordLength } from './styles.ts'
import { Alert, Icon, Logo, LogoMark, Spinner, type User } from './ui.tsx'

type Mode = 'login' | 'register' | 'code'

/**
 * Register and password login both answer with this instead of a user:
 * the server has emailed a 6-digit code that finishes the step.
 */
type CodeChallenge = { codeRequired: true; purpose: 'verifyEmail' | 'login'; maskedEmail: string }

const resendCooldown = 60

/** A rough guide for the person typing; the server enforces the real rule. */
function strengthOf(password: string): { score: 0 | 1 | 2 | 3; label: string } {
  if (password.length < minPasswordLength) return { score: 0, label: `At least ${minPasswordLength} characters` }
  const variety = [/[a-z]/, /[A-Z]/, /\d/, /[^A-Za-z0-9]/].filter((r) => r.test(password)).length
  if (password.length >= 14 || (password.length >= 10 && variety >= 3)) return { score: 3, label: 'Strong' }
  if (variety >= 2) return { score: 2, label: 'Okay' }
  return { score: 1, label: 'Weak. Add numbers, capitals or symbols' }
}

const strengthColors = ['bg-line', 'bg-red-500', 'bg-amber-500', 'bg-emerald-500']

export function PasswordInput({
  id,
  value,
  onChange,
  autoComplete,
  minLength,
}: {
  id: string
  value: string
  onChange: (v: string) => void
  autoComplete: string
  minLength?: number
}) {
  const [show, setShow] = useState(false)
  return (
    <div className="relative">
      <input
        id={id}
        required
        type={show ? 'text' : 'password'}
        autoComplete={autoComplete}
        minLength={minLength}
        maxLength={128}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        className={`${field} pr-11`}
      />
      <button
        type="button"
        aria-label={show ? 'Hide password' : 'Show password'}
        onClick={() => setShow((s) => !s)}
        className="absolute top-1/2 right-1.5 flex size-8 -translate-y-1/2 cursor-pointer items-center justify-center rounded-md text-muted hover:text-ink"
      >
        <Icon name={show ? 'eyeOff' : 'eye'} className="size-[18px]" />
      </button>
    </div>
  )
}

export default function LoginPage({
  googleEnabled,
  onSignedIn,
  onGoogleToken,
  initialError,
  initialMode = 'login',
}: {
  googleEnabled: boolean
  initialMode?: 'login' | 'register'
  onSignedIn: (user: User) => void
  onGoogleToken: (idToken: string | undefined) => Promise<void>
  initialError: string | null
}) {
  const [mode, setMode] = useState<Mode>(initialMode)
  const [name, setName] = useState('')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(initialError)
  const [notice, setNotice] = useState<string | null>(null)

  // Second step: the emailed code
  const [purpose, setPurpose] = useState<CodeChallenge['purpose']>('login')
  const [maskedEmail, setMaskedEmail] = useState('')
  const [code, setCode] = useState('')
  const [rememberDevice, setRememberDevice] = useState(false)
  const [cooldown, setCooldown] = useState(0)

  useEffect(() => {
    if (cooldown <= 0) return
    const t = window.setTimeout(() => setCooldown((c) => c - 1), 1000)
    return () => window.clearTimeout(t)
  }, [cooldown])

  const isLogin = mode === 'login'
  const strength = strengthOf(password)
  const mismatch = mode === 'register' && confirm.length > 0 && confirm !== password

  function fail(err: unknown, fallback401: string) {
    if (err instanceof HttpError && err.status === 404) setError('Email sign-in isn’t available on the server yet. Use Google for now.')
    else if (err instanceof HttpError && err.status === 401) setError(fallback401)
    else setError(messageOf(err))
  }

  async function submit(e: FormEvent) {
    e.preventDefault()
    if (mode === 'register' && password !== confirm) {
      setError('The passwords don’t match.')
      return
    }
    setBusy(true)
    setError(null)
    setNotice(null)
    try {
      const response = await request(isLogin ? '/api/auth/login' : '/api/auth/register', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(isLogin ? { email, password } : { name, email, password }),
      })
      const body: User | CodeChallenge = await response.json()
      if ('codeRequired' in body && body.codeRequired) {
        setPurpose(body.purpose)
        setMaskedEmail(body.maskedEmail)
        setPassword('')
        setConfirm('')
        setCode('')
        setCooldown(resendCooldown)
        setMode('code')
        setBusy(false)
        return
      }
      onSignedIn(body as User)
    } catch (err) {
      fail(err, 'That email and password don’t match.')
      setBusy(false)
    }
  }

  async function verify(e: FormEvent) {
    e.preventDefault()
    setBusy(true)
    setError(null)
    setNotice(null)
    try {
      const response = await request('/api/auth/code/verify', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ code: code.trim(), rememberDevice: purpose === 'login' && rememberDevice }),
      })
      onSignedIn(await response.json())
    } catch (err) {
      if (err instanceof HttpError && err.status === 410) {
        // The attempt expired: start over.
        setMode(purpose === 'verifyEmail' ? 'register' : 'login')
        setError(purpose === 'verifyEmail' ? 'That code expired. Please sign up again.' : 'That sign-in expired. Please log in again.')
      } else {
        fail(err, 'That code isn’t right, or it has expired.')
      }
      setBusy(false)
    }
  }

  async function resend() {
    setError(null)
    setNotice(null)
    try {
      await request('/api/auth/code/resend', { method: 'POST' })
      setCooldown(resendCooldown)
      setNotice('We sent you a new code.')
    } catch (err) {
      fail(err, 'That sign-in expired. Please log in again.')
    }
  }

  function switchMode() {
    setMode(isLogin ? 'register' : 'login')
    setError(null)
    setNotice(null)
    setConfirm('')
  }

  return (
    <div className="flex min-h-screen flex-col bg-canvas">
      <header className="px-6 py-6 sm:px-10">
        <a href="#/" aria-label="AI Mock Interview, home" className="inline-block">
          <Logo />
        </a>
      </header>
      <main className="flex flex-1 items-center justify-center px-5 pt-6 pb-16">
        <div className="w-full max-w-[400px] rounded-2xl border border-line bg-white px-7 pt-9 pb-8 shadow-[0_1px_2px_rgba(15,23,42,0.04),0_8px_24px_rgba(15,23,42,0.05)] sm:px-9">
          {mode === 'code' ? (
            <>
              <div className="flex flex-col items-center text-center">
                <span className="mb-5 flex size-11 items-center justify-center rounded-xl bg-brand-soft text-brand">
                  <Icon name="mail" className="size-5" />
                </span>
                <h1 className="text-[26px] font-bold tracking-[-0.03em]">
                  {purpose === 'verifyEmail' ? 'Verify your email' : 'Check your email'}
                </h1>
                <p className="mt-2 text-sm leading-relaxed text-muted">
                  We sent a 6-digit code to <span className="font-semibold text-ink">{maskedEmail}</span>.{' '}
                  {purpose === 'verifyEmail' ? 'Enter it to create your account.' : 'Enter it to finish logging in.'} It expires in 10 minutes.
                </p>
              </div>
              <form onSubmit={verify} className="mt-7 flex flex-col gap-3.5">
                <label className="flex flex-col gap-1.5 text-[13px] font-semibold">
                  Verification code
                  <input
                    required
                    autoFocus
                    inputMode="numeric"
                    autoComplete="one-time-code"
                    pattern="[0-9]{6}"
                    maxLength={6}
                    placeholder="123456"
                    value={code}
                    onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))}
                    className={`${field} text-center text-xl font-semibold tracking-[0.4em]`}
                  />
                </label>
                {purpose === 'login' && (
                  <label className="flex cursor-pointer items-center gap-2.5 text-sm text-subtle">
                    <input
                      type="checkbox"
                      checked={rememberDevice}
                      onChange={(e) => setRememberDevice(e.target.checked)}
                      className="size-4 accent-brand"
                    />
                    Remember this device for 30 days
                  </label>
                )}
                {error && <Alert>{error}</Alert>}
                {notice && <p role="status" className="text-center text-[13px] text-good">{notice}</p>}
                <button type="submit" disabled={busy} className={`${btn.primary} mt-1 w-full`}>
                  {busy && <Spinner className="size-4 border-white/40 border-t-white" />}
                  {purpose === 'verifyEmail' ? 'Verify and create account' : 'Verify and log in'}
                </button>
              </form>
              <div className="mt-6 flex flex-col items-center gap-3 text-sm">
                <button
                  type="button"
                  onClick={resend}
                  disabled={cooldown > 0}
                  className="cursor-pointer font-semibold text-brand hover:text-brand-hover disabled:cursor-default disabled:text-muted"
                >
                  {cooldown > 0 ? `Resend code in ${cooldown}s` : 'Didn’t get it? Resend code'}
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setMode(purpose === 'verifyEmail' ? 'register' : 'login')
                    setError(null)
                    setNotice(null)
                  }}
                  className="inline-flex cursor-pointer items-center gap-1.5 text-muted hover:text-ink"
                >
                  <Icon name="arrowLeft" className="size-4" />
                  {purpose === 'verifyEmail' ? 'Back to sign up' : 'Back to log in'}
                </button>
              </div>
            </>
          ) : (
            <>
              <div className="flex flex-col items-center text-center">
                <LogoMark size={44} className="mb-5" />
                <h1 className="text-[26px] font-bold tracking-[-0.03em]">{isLogin ? 'Welcome back' : 'Create your account'}</h1>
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
                    maxLength={254}
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                    className={field}
                  />
                </label>
                <div className="flex flex-col gap-1.5">
                  <label htmlFor="password" className="text-[13px] font-semibold">
                    Password
                  </label>
                  <PasswordInput
                    id="password"
                    value={password}
                    onChange={setPassword}
                    autoComplete={isLogin ? 'current-password' : 'new-password'}
                    minLength={isLogin ? undefined : minPasswordLength}
                  />
                  {!isLogin && (
                    <div className="mt-1 flex flex-col gap-1.5" aria-live="polite">
                      <div className="grid grid-cols-3 gap-1.5" aria-hidden="true">
                        {[1, 2, 3].map((i) => (
                          <span
                            key={i}
                            className={`h-1 rounded-full ${strength.score >= i ? strengthColors[strength.score] : 'bg-line'}`}
                          />
                        ))}
                      </div>
                      <p className="text-xs text-muted">{password ? strength.label : `At least ${minPasswordLength} characters`}</p>
                    </div>
                  )}
                </div>
                {!isLogin && (
                  <div className="flex flex-col gap-1.5">
                    <label htmlFor="confirm" className="text-[13px] font-semibold">
                      Confirm password
                    </label>
                    <PasswordInput id="confirm" value={confirm} onChange={setConfirm} autoComplete="new-password" />
                    {mismatch && <p className="text-xs text-weak">The passwords don’t match.</p>}
                  </div>
                )}

                {error && <Alert>{error}</Alert>}

                <button type="submit" disabled={busy || mismatch} className={`${btn.primary} mt-1 w-full`}>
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
            </>
          )}
        </div>
      </main>
      <footer className="flex flex-wrap justify-center gap-x-6 gap-y-1 px-6 pb-7 text-[13px] text-muted">
        <span>Resume analysis</span>
        <span aria-hidden="true">·</span>
        <span>Adaptive follow-up questions</span>
        <span aria-hidden="true">·</span>
        <span>Instant feedback</span>
      </footer>
    </div>
  )
}
