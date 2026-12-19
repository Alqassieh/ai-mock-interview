import { GoogleLogin, googleLogout, GoogleOAuthProvider } from '@react-oauth/google'
import { useEffect, useState, useSyncExternalStore } from 'react'
import InterviewPage from './InterviewPage.tsx'
import MyInterviews from './MyInterviews.tsx'
import MyResumes from './MyResumes.tsx'
import SystemHealth from './SystemHealth.tsx'

type User = { id: string; email: string; name: string; pictureUrl: string | null }

const clientId: string | undefined = import.meta.env.VITE_GOOGLE_CLIENT_ID

function subscribeToHash(onChange: () => void) {
  window.addEventListener('hashchange', onChange)
  return () => window.removeEventListener('hashchange', onChange)
}

export default function App() {
  // The interview is in the URL (#/interviews/{id}), so that refresh and the back button work.
  const hash = useSyncExternalStore(subscribeToHash, () => window.location.hash)
  const interviewId = hash.match(/^#\/interviews\/([\w-]+)$/)?.[1]
  // undefined while the session is being restored, null when signed out
  const [user, setUser] = useState<User | null | undefined>(undefined)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    fetch('/api/auth/me', { signal: controller.signal })
      .then(async (response) => {
        if (response.ok) {
          setUser(await response.json())
          return
        }
        setUser(null)
        if (response.status !== 401) setError(`Could not check your session (HTTP ${response.status})`)
      })
      .catch(() => {
        if (controller.signal.aborted) return
        setUser(null)
        setError('Could not reach the server')
      })
    return () => controller.abort()
  }, [])

  async function signIn(idToken: string | undefined) {
    setError(null)
    try {
      const response = await fetch('/api/auth/google', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ idToken }),
      })
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      setUser(await response.json())
    } catch (e) {
      setError(`Sign-in failed (${(e as Error).message})`)
    }
  }

  async function signOut() {
    setError(null)
    try {
      const response = await fetch('/api/auth/logout', { method: 'POST' })
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      googleLogout() // stops Google from automatically selecting this account next time
      window.location.hash = ''
      setUser(null)
    } catch (e) {
      setError(`Sign-out failed (${(e as Error).message})`)
    }
  }

  function onSessionExpired() {
    setUser(null)
    setError('Your session has expired. Please sign in again.')
  }

  if (user) {
    return (
      <main className="flex min-h-screen flex-col items-center gap-8 bg-slate-50 p-6 text-slate-900">
        <header className="flex w-full max-w-2xl items-center gap-4">
          {user.pictureUrl && (
            <img src={user.pictureUrl} alt="" referrerPolicy="no-referrer" className="size-12 rounded-full" />
          )}
          <h1 className="min-w-0 flex-1 truncate text-2xl font-semibold">Welcome, {user.name}</h1>
          <button
            type="button"
            onClick={signOut}
            className="cursor-pointer rounded-md border border-slate-300 bg-white px-4 py-2 hover:bg-slate-100"
          >
            Log out
          </button>
        </header>
        {error && <p className="text-red-700">{error}</p>}
        {interviewId ? (
          <InterviewPage key={interviewId} id={interviewId} onSessionExpired={onSessionExpired} />
        ) : (
          <>
            <MyResumes onSessionExpired={onSessionExpired} />
            <MyInterviews onSessionExpired={onSessionExpired} />
          </>
        )}
      </main>
    )
  }

  return (
    <main className="flex min-h-screen flex-col items-center justify-center gap-6 bg-slate-50 text-slate-900">
      <h1 className="text-3xl font-semibold">AI Mock Interview</h1>
      {user === undefined && <p className="text-slate-500">Loading…</p>}
      {user === null && !clientId && (
        <p className="text-red-700">VITE_GOOGLE_CLIENT_ID is not set in frontend/.env.local (see README)</p>
      )}
      {user === null && clientId && (
        <GoogleOAuthProvider clientId={clientId}>
          <GoogleLogin
            onSuccess={({ credential }) => signIn(credential)}
            onError={() => setError('Google sign-in failed')}
          />
        </GoogleOAuthProvider>
      )}
      {error && <p className="text-red-700">{error}</p>}
      <SystemHealth />
    </main>
  )
}
