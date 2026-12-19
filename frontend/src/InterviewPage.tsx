import { useEffect, useState } from 'react'
import AnalysisView from './AnalysisView.tsx'
import { HttpError, messageOf, request } from './api.ts'
import QuestionView from './QuestionView.tsx'
import ResultsView from './ResultsView.tsx'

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
}

const pollInterval = 2000

export default function InterviewPage({ id, onSessionExpired }: { id: string; onSessionExpired: () => void }) {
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

  return (
    <div className="flex w-full max-w-2xl flex-col gap-6">
      {status !== 'inProgress' && (
        <a href="#" className="text-blue-700 hover:underline">
          ← Dashboard
        </a>
      )}
      {interview && (
        <h2 className="text-xl font-semibold break-words">Mock interview: {interview.jobTitle}</h2>
      )}
      {error && (
        <p role="alert" className="rounded-md border border-red-200 bg-red-50 p-3 text-red-700">
          {error}
        </p>
      )}
      {!interview && !error && <p className="text-slate-500">Loading…</p>}

      {interview && status === 'ready' && (
        <AnalysisView interview={interview} onStart={() => setStatus('inProgress')} />
      )}
      {status === 'inProgress' && (
        <QuestionView interviewId={id} onStatus={setStatus} onSessionExpired={onSessionExpired} />
      )}
      {status === 'evaluating' && (
        <p
          role="status"
          className="flex flex-col items-center gap-4 rounded-lg border border-slate-200 bg-white p-12 text-lg"
        >
          <span className="size-10 animate-spin rounded-full border-4 border-blue-200 border-t-blue-700" />
          Evaluating your answers…
          <span className="text-sm text-slate-500">You can leave this page, the results are saved.</span>
        </p>
      )}
      {status === 'evaluationFailed' && (
        <section className="flex flex-col items-start gap-3 rounded-lg border border-red-200 bg-red-50 p-5">
          <p className="text-red-800">Your answers are saved, but evaluating them failed.</p>
          <button
            type="button"
            onClick={retryEvaluation}
            className="cursor-pointer rounded-md bg-blue-700 px-4 py-2 text-white hover:bg-blue-800"
          >
            Try again
          </button>
        </section>
      )}
      {status === 'completed' && <ResultsView interviewId={id} onError={handleError} />}
    </div>
  )
}
