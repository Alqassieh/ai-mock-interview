import { useState, type FormEvent } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import { PageHeader } from './Layout.tsx'
import { PasswordInput } from './LoginPage.tsx'
import { btn, field } from './styles.ts'
import { Alert, Avatar, Icon, Spinner, type User } from './ui.tsx'

type Step = 'idle' | 'enterCode' | 'showBackupCodes' | 'confirmDisable'

function Card({ title, description, children }: { title: string; description?: string; children: React.ReactNode }) {
  return (
    <section className="rounded-2xl border border-line p-6 sm:p-7">
      <h2 className="text-lg font-bold tracking-[-0.02em]">{title}</h2>
      {description && <p className="mt-1.5 text-sm leading-relaxed text-muted">{description}</p>}
      <div className="mt-5">{children}</div>
    </section>
  )
}

export default function SettingsPage({
  user,
  onUserChange,
  onSessionExpired,
}: {
  user: User
  onUserChange: (user: User) => void
  onSessionExpired: () => void
}) {
  const [step, setStep] = useState<Step>('idle')
  const [code, setCode] = useState('')
  const [password, setPassword] = useState('')
  const [backupCodes, setBackupCodes] = useState<string[]>([])
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [copied, setCopied] = useState(false)

  const enabled = user.twoFactorEnabled === true
  const hasPassword = user.hasPassword !== false

  function handleError(e: unknown, wrongCode?: string) {
    if (e instanceof HttpError && e.status === 401 && !wrongCode) onSessionExpired()
    else if (e instanceof HttpError && e.status === 404) setError('Two-step verification isn’t available on the server yet.')
    else if (e instanceof HttpError && (e.status === 400 || e.status === 401) && wrongCode) setError(wrongCode)
    else setError(messageOf(e))
  }

  async function run(action: () => Promise<void>) {
    setBusy(true)
    setError(null)
    try {
      await action()
    } finally {
      setBusy(false)
    }
  }

  // Turning on: email a code to the account address, then confirm it.
  const startEnable = () =>
    run(async () => {
      try {
        await request('/api/auth/2fa/email/start', { method: 'POST' })
        setCode('')
        setStep('enterCode')
      } catch (e) {
        handleError(e)
      }
    })

  const confirmEnable = (e: FormEvent) => {
    e.preventDefault()
    return run(async () => {
      try {
        const response = await request('/api/auth/2fa/email/confirm', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ code: code.trim() }),
        })
        const { backupCodes: codes }: { backupCodes: string[] } = await response.json()
        setBackupCodes(codes)
        setStep('showBackupCodes')
        onUserChange({ ...user, twoFactorEnabled: true })
      } catch (err) {
        handleError(err, 'That code isn’t right, or it has expired.')
      }
    })
  }

  const disable = (e: FormEvent) => {
    e.preventDefault()
    return run(async () => {
      try {
        await request('/api/auth/2fa/disable', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ password }),
        })
        setPassword('')
        setStep('idle')
        onUserChange({ ...user, twoFactorEnabled: false })
      } catch (err) {
        handleError(err, 'That password isn’t right.')
      }
    })
  }

  async function copyCodes() {
    try {
      await navigator.clipboard.writeText(backupCodes.join('\n'))
      setCopied(true)
    } catch {
      setError('Couldn’t copy. Select the codes and copy them by hand.')
    }
  }

  function downloadCodes() {
    const text = `AI Mock Interview backup codes for ${user.email}\nEach code works once.\n\n${backupCodes.join('\n')}\n`
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain' }))
    const a = document.createElement('a')
    a.href = url
    a.download = 'ai-mock-interview-backup-codes.txt'
    a.click()
    URL.revokeObjectURL(url)
  }

  return (
    <>
      <PageHeader title="Account and security" subtitle="Manage how you sign in." />

      <div className="mt-10 flex max-w-[720px] flex-col gap-5">
        <Card title="Account">
          <div className="flex items-center gap-4">
            <Avatar user={user} size={48} />
            <div className="min-w-0">
              <p className="truncate text-[15px] font-semibold">{user.name}</p>
              <p className="truncate text-sm text-muted">{user.email}</p>
            </div>
          </div>
          <dl className="mt-5 grid grid-cols-[140px_minmax(0,1fr)] gap-y-3 border-t border-line-soft pt-5 text-sm">
            <dt className="text-muted">Sign-in methods</dt>
            <dd className="font-medium">
              {[hasPassword && 'Email and password', user.hasGoogle && 'Google'].filter(Boolean).join(' · ') || 'Google'}
            </dd>
          </dl>
        </Card>

        <Card
          title="Two-step verification"
          description="When it’s on, logging in with your password also asks for a 6-digit code we email you. Someone who learns your password still can’t get in."
        >
          {!hasPassword ? (
            <p className="flex gap-3 rounded-xl bg-canvas p-4 text-sm leading-relaxed text-subtle">
              <Icon name="shield" className="mt-0.5 size-4 shrink-0 text-brand" />
              You sign in with Google, so your Google account’s own 2-step verification protects this account.
            </p>
          ) : (
            <div className="flex flex-col gap-5">
              <div className="flex flex-wrap items-center justify-between gap-4">
                <span
                  className={`inline-flex items-center gap-2 rounded-full px-3 py-1 text-[13px] font-semibold ${
                    enabled ? 'bg-good-bg text-good' : 'bg-line-soft text-muted'
                  }`}
                >
                  <span className={`size-1.5 rounded-full ${enabled ? 'bg-emerald-500' : 'bg-slate-400'}`} />
                  {enabled ? 'On' : 'Off'}
                </span>
                {step === 'idle' &&
                  (enabled ? (
                    <button type="button" onClick={() => setStep('confirmDisable')} className={btn.small}>
                      Turn off
                    </button>
                  ) : (
                    <button type="button" onClick={startEnable} disabled={busy} className={`${btn.primary} h-10 text-sm`}>
                      {busy && <Spinner className="size-4 border-white/40 border-t-white" />}
                      Turn on
                    </button>
                  ))}
              </div>

              {step === 'enterCode' && (
                <form onSubmit={confirmEnable} className="flex flex-col gap-3.5 border-t border-line-soft pt-5">
                  <p className="text-sm text-subtle">
                    We sent a 6-digit code to <span className="font-semibold text-ink">{user.email}</span>. Enter it to finish.
                  </p>
                  <div className="flex flex-wrap gap-3">
                    <input
                      required
                      autoFocus
                      inputMode="numeric"
                      autoComplete="one-time-code"
                      pattern="[0-9]{6}"
                      maxLength={6}
                      placeholder="123456"
                      aria-label="Verification code"
                      value={code}
                      onChange={(e) => setCode(e.target.value.replace(/\D/g, ''))}
                      className={`${field} w-44 text-center text-lg font-semibold tracking-[0.35em]`}
                    />
                    <button type="submit" disabled={busy} className={`${btn.primary} h-11`}>
                      {busy && <Spinner className="size-4 border-white/40 border-t-white" />}
                      Confirm
                    </button>
                    <button type="button" onClick={() => setStep('idle')} className={btn.ghost}>
                      Cancel
                    </button>
                  </div>
                </form>
              )}

              {step === 'showBackupCodes' && (
                <div className="flex flex-col gap-4 border-t border-line-soft pt-5">
                  <div className="flex gap-3 rounded-xl border border-okay-line bg-okay-bg p-4 text-sm leading-relaxed text-okay">
                    <Icon name="key" className="mt-0.5 size-4 shrink-0" />
                    <span>
                      <span className="font-semibold">Save these backup codes now.</span> Each one works once, if you can’t get the email. You won’t see them again.
                    </span>
                  </div>
                  <ul className="grid grid-cols-2 gap-2 rounded-xl bg-canvas p-4 font-mono text-[15px] sm:grid-cols-5">
                    {backupCodes.map((c) => (
                      <li key={c}>{c}</li>
                    ))}
                  </ul>
                  <div className="flex flex-wrap gap-3">
                    <button type="button" onClick={copyCodes} className={btn.small}>
                      <Icon name={copied ? 'check' : 'copy'} className="size-4" />
                      {copied ? 'Copied' : 'Copy'}
                    </button>
                    <button type="button" onClick={downloadCodes} className={btn.small}>
                      Download .txt
                    </button>
                    <button type="button" onClick={() => setStep('idle')} className={`${btn.primary} h-9 px-4 text-sm`}>
                      I’ve saved them
                    </button>
                  </div>
                </div>
              )}

              {step === 'confirmDisable' && (
                <form onSubmit={disable} className="flex flex-col gap-3.5 border-t border-line-soft pt-5">
                  <label htmlFor="disable-password" className="text-sm text-subtle">
                    Enter your password to turn off two-step verification.
                  </label>
                  <div className="flex flex-wrap gap-3">
                    <div className="w-full max-w-[300px]">
                      <PasswordInput id="disable-password" value={password} onChange={setPassword} autoComplete="current-password" />
                    </div>
                    <button type="submit" disabled={busy} className={`${btn.secondary} h-11 border-weak-line text-weak hover:bg-weak-bg`}>
                      Turn off
                    </button>
                    <button type="button" onClick={() => setStep('idle')} className={btn.ghost}>
                      Cancel
                    </button>
                  </div>
                </form>
              )}

              {error && <Alert>{error}</Alert>}
            </div>
          )}
        </Card>
      </div>
    </>
  )
}
