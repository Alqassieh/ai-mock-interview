import { useState } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import { PageHeader } from './Layout.tsx'
import { btn } from './styles.ts'
import { Alert, Avatar, Icon, Spinner, type User } from './ui.tsx'

function Card({ title, description, children }: { title: string; description?: string; children: React.ReactNode }) {
  return (
    <section className="rounded-2xl border border-line p-6 sm:p-7">
      <h2 className="text-lg font-bold tracking-[-0.02em]">{title}</h2>
      {description && <p className="mt-1.5 text-sm leading-relaxed text-muted">{description}</p>}
      <div className="mt-5">{children}</div>
    </section>
  )
}

export default function SettingsPage({ user, onSessionExpired }: { user: User; onSessionExpired: () => void }) {
  const [busy, setBusy] = useState(false)
  const [done, setDone] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const hasPassword = user.hasPassword !== false
  const methods = [hasPassword && 'Email and password', user.hasGoogle && 'Google'].filter(Boolean).join(' · ') || 'Google'

  async function forgetDevices() {
    setBusy(true)
    setError(null)
    try {
      await request('/api/auth/devices/forget', { method: 'POST' })
      setDone(true)
    } catch (e) {
      if (e instanceof HttpError && e.status === 401) onSessionExpired()
      else if (e instanceof HttpError && e.status === 404) setError('This isn’t available on the server yet.')
      else setError(messageOf(e))
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <PageHeader title="Account" subtitle="Your profile and how you sign in." />

      <div className="mt-10 flex max-w-[720px] flex-col gap-5">
        <Card title="Profile">
          <div className="flex items-center gap-4">
            <Avatar user={user} size={48} />
            <div className="min-w-0">
              <p className="truncate text-[15px] font-semibold">{user.name}</p>
              <p className="truncate text-sm text-muted">{user.email}</p>
            </div>
          </div>
          <dl className="mt-5 grid grid-cols-[140px_minmax(0,1fr)] gap-y-3 border-t border-line-soft pt-5 text-sm">
            <dt className="text-muted">Sign-in methods</dt>
            <dd className="font-medium">{methods}</dd>
          </dl>
        </Card>

        <Card title="Sign-in security">
          <ul className="flex flex-col gap-3 text-sm leading-relaxed text-subtle">
            {hasPassword && (
              <li className="flex gap-3">
                <Icon name="mail" className="mt-0.5 size-4 shrink-0 text-brand" />
                Every password sign-in needs a 6-digit code we email you, so a stolen password alone can’t get in.
              </li>
            )}
            {user.hasGoogle && (
              <li className="flex gap-3">
                <Icon name="shield" className="mt-0.5 size-4 shrink-0 text-brand" />
                Google sign-in is protected by your Google account, including its own 2-step verification.
              </li>
            )}
          </ul>

          {hasPassword && (
            <div className="mt-6 flex flex-col gap-3 border-t border-line-soft pt-5">
              <p className="text-sm font-semibold">Remembered devices</p>
              <p className="text-sm text-muted">
                Devices where you ticked “Remember this device” skip the code for 30 days. Forget them all to ask for a code again everywhere.
              </p>
              <div>
                {done ? (
                  <p role="status" className="inline-flex items-center gap-2 text-sm font-semibold text-good">
                    <Icon name="check" className="size-4" />
                    Done. Every device will ask for a code next time.
                  </p>
                ) : (
                  <button type="button" onClick={forgetDevices} disabled={busy} className={btn.small}>
                    {busy && <Spinner className="size-4" />}
                    Forget all remembered devices
                  </button>
                )}
              </div>
            </div>
          )}

          {error && (
            <div className="mt-4">
              <Alert>{error}</Alert>
            </div>
          )}
        </Card>
      </div>
    </>
  )
}
