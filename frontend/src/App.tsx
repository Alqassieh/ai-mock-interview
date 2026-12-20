import { googleLogout, GoogleOAuthProvider } from '@react-oauth/google'
import { useEffect, useState, useSyncExternalStore } from 'react'
import Dashboard from './Dashboard.tsx'
import InterviewPage from './InterviewPage.tsx'
import { AppShell } from './Layout.tsx'
import LoginPage from './LoginPage.tsx'
import NewInterview from './NewInterview.tsx'
import ResumesPage from './ResumesPage.tsx'
import SettingsPage from './SettingsPage.tsx'
import { Alert, LogoMark, Spinner, type User } from './ui.tsx'

const clientId: string | undefined = import.meta.env.VITE_GOOGLE_CLIENT_ID

function subscribeToHash(onChange: () => void) {
  window.addEventListener('hashchange', onChange)
  return () => window.removeEventListener('hashchange', onChange)
}

/*
 * Routes live in the URL hash so refresh and the back button work:
 *   #/                    dashboard
 *   #/resumes             resumes
 *   #/settings            account and security
 *   #/new  #/new/{id}     start an interview (optionally with a resume picked)
 *   #/interviews/{id}     analysis → interview → results
 */
type Route =
  | { page: 'dashboard' }
  | { page: 'resumes' }
  | { page: 'settings' }
  | { page: 'new'; resumeId?: string }
  | { page: 'interview'; id: string }

function parse(hash: string): Route {
  const interview = hash.match(/^#\/interviews\/([\w-]+)$/)
  if (interview) return { page: 'interview', id: interview[1] }
  const start = hash.match(/^#\/new(?:\/([\w-]+))?$/)
  if (start) return { page: 'new', resumeId: start[1] }
  if (hash === '#/resumes') return { page: 'resumes' }
  if (hash === '#/settings') return { page: 'settings' }
  return { page: 'dashboard' }
}

export default function App() {
  const hash = useSyncExternalStore(subscribeToHash, () => window.location.hash)
  const route = parse(hash)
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

  async function signInWithGoogle(idToken: string | undefined) {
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
      setError(`Google sign-in failed (${(e as Error).message})`)
    }
  }

  async function signOut() {
    setError(null)
    try {
      const response = await fetch('/api/auth/logout', { method: 'POST' })
      if (!response.ok) throw new Error(`HTTP ${response.status}`)
      if (clientId) googleLogout() // stops Google from automatically selecting this account next time
      window.location.hash = ''
      setUser(null)
    } catch (e) {
      setError(`Sign-out failed (${(e as Error).message})`)
    }
  }

  function onSessionExpired() {
    setUser(null)
    setError('Your session has expired. Please log in again.')
  }

  if (user === undefined) {
    return (
      <div role="status" className="flex min-h-screen flex-col items-center justify-center gap-5 bg-canvas">
        <LogoMark size={44} />
        <Spinner />
        <span className="sr-only">Loading</span>
      </div>
    )
  }

  if (user === null) {
    const page = (
      <LoginPage
        key={error ?? ''}
        googleEnabled={Boolean(clientId)}
        onSignedIn={setUser}
        onGoogleToken={signInWithGoogle}
        initialError={error}
      />
    )
    return clientId ? <GoogleOAuthProvider clientId={clientId}>{page}</GoogleOAuthProvider> : page
  }

  if (route.page === 'interview') {
    return (
      <InterviewPage
        key={route.id}
        id={route.id}
        user={user}
        onSignOut={signOut}
        onSessionExpired={onSessionExpired}
      />
    )
  }

  return (
    <AppShell user={user} section={route.page === 'resumes' ? 'resumes' : route.page === 'dashboard' ? 'dashboard' : null} onSignOut={signOut}>
      {error && (
        <div className="mb-8">
          <Alert>{error}</Alert>
        </div>
      )}
      {route.page === 'dashboard' && <Dashboard user={user} onSessionExpired={onSessionExpired} />}
      {route.page === 'resumes' && <ResumesPage onSessionExpired={onSessionExpired} />}
      {route.page === 'settings' && <SettingsPage user={user} onUserChange={setUser} onSessionExpired={onSessionExpired} />}
      {route.page === 'new' && (
        <NewInterview key={route.resumeId ?? ''} initialResumeId={route.resumeId} onSessionExpired={onSessionExpired} />
      )}
    </AppShell>
  )
}
