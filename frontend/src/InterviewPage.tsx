import { useEffect, useState } from 'react'
import AnalysisView from './AnalysisView.tsx'
import { HttpError, messageOf, request } from './api.ts'
import type { InterviewJob } from './jobs.ts'
import { AppShell } from './Layout.tsx'
import QuestionView from './QuestionView.tsx'
import ResultsView from './ResultsView.tsx'
import { Alert, Icon, LogoMark, Skeleton, Spinner, type User } from './ui.tsx'
import { btn } from './styles.ts'

export type InterviewStatus = 'ready' | 'inProgress' | 'evaluating' | 'evaluationFailed' | 'completed'

export type Interview = {
  id: string
  jobTitle: string
  status: InterviewStatus
  analysis: {
    skills: string[]
    experienceLevel: string
    matchingKeywords: string[]
    missingKeywords: string[]
    summary: string
  }
  questionCount: number
  secondsPerQuestion: number
  /** Missing until the backend sends it. */
  job?: InterviewJob
}

const pollInterval = 2000

type Props = { id: string; user: User; onSignOut: () => void; onSessionExpired: () => void }

export default function InterviewPage({ id, user, onSignOut, onSessionExpired }: Props) {
  const [interview, setInterview] = useState<Interview | null>(null)
  const [error, setError] = useState<string | null>(null)
  const status = interview?.status

  function setStatus(status: InterviewStatus) {
    setInterview((current) => current && { ...current, status })
  }

  function handleError(e: unknown) {
    if (e instanceof HttpError && e.status === 401) onSessionExpired()
    else if (e instanceof HttpError && e.status === 404) setError('This interview was not found.')
    else setError(messageOf(e))
  }

  // Loads the interview, and keeps checking while it is being evaluated.
  useEffect(() => {
    if (status && status !== 'evaluating') return
    const controller = new AbortController()
    let timer: number | undefined
    async function load() {
      try {
        const response = await request(`/api/interviews/${id}`, { signal: controller.signal })
        const loaded: Interview = await response.json()
        setInterview(loaded)
        setError(null)
        if (loaded.status === 'evaluating') timer = window.setTimeout(load, pollInterval)
      } catch (e) {
        if (controller.signal.aborted) return
        handleError(e)
        if (status === 'evaluating') timer = window.setTimeout(load, pollInterval)
      }
    }
    load()
    return () => {
      controller.abort()
      window.clearTimeout(timer)
    }
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- only when the interview or its status changes
  }, [id, status])

  async function retryEvaluation() {
    setError(null)
    try {
      await request(`/api/interviews/${id}/retry-evaluation`, { method: 'POST' })
      setStatus('evaluating')
    } catch (e) {
      handleError(e)
    }
  }

  // The interview and its results take the whole screen, with their own sidebar.
  if (interview && status === 'inProgress') {
    return <QuestionView interview={interview} user={user} onStatus={setStatus} onSessionExpired={onSessionExpired} />
  }
  if (interview && status === 'completed') {
    return <ResultsView interview={interview} user={user} onError={handleError} />
  }

  return (
    <AppShell user={user} section={null} onSignOut={onSignOut}>
      <a href="#/" className="mb-8 inline-flex items-center gap-2 text-sm font-medium text-muted hover:text-ink">
        <Icon name="arrowLeft" className="size-4" />
        Dashboard
      </a>

      {error && <Alert>{error}</Alert>}

      {!interview && !error && (
        <div className="flex flex-col gap-4">
          <Skeleton className="h-10 w-80" />
          <Skeleton className="h-5 w-96" />
          <Skeleton className="mt-6 h-48" />
        </div>
      )}

      {interview && status === 'ready' && <AnalysisView interview={interview} onStart={() => setStatus('inProgress')} />}

      {interview && status === 'evaluating' && (
        <div role="status" className="flex min-h-[420px] flex-col items-center justify-center gap-6 text-center">
          <div className="relative">
            <LogoMark size={56} />
            <Spinner className="absolute -inset-3 size-[80px] border-[3px]" />
          </div>
          <div>
            <p className="text-xl font-bold tracking-[-0.02em]">Evaluating your answers…</p>
            <p className="mt-2 text-sm text-muted">You can leave this page. Your results are saved and will be on your dashboard.</p>
          </div>
        </div>
      )}

      {interview && status === 'evaluationFailed' && (
        <div className="flex flex-col items-start gap-4 rounded-2xl border border-weak-line bg-weak-bg p-6">
          <p className="text-[15px] font-semibold text-weak">Your answers are saved, but evaluating them failed.</p>
          <button type="button" onClick={retryEvaluation} className={btn.primary}>
            Try again
          </button>
        </div>
      )}
    </AppShell>
  )
}
