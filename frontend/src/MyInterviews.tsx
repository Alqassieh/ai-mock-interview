import { useEffect, useState } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import type { InterviewStatus } from './InterviewPage.tsx'

type InterviewListItem = {
  id: string
  jobTitle: string
  status: InterviewStatus
  createdAt: string
  overallScore: number | null
}

const statusLabels: Record<InterviewStatus, string> = {
  ready: 'Not started',
  inProgress: 'In progress',
  evaluating: 'Evaluating',
  evaluationFailed: 'Evaluation failed',
  completed: 'Completed',
}

export default function MyInterviews({ onSessionExpired }: { onSessionExpired: () => void }) {
  const [interviews, setInterviews] = useState<InterviewListItem[] | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    request('/api/interviews', { signal: controller.signal })
      .then(async (response) => setInterviews(await response.json()))
      .catch((e) => {
        if (controller.signal.aborted) return
        if (e instanceof HttpError && e.status === 401) onSessionExpired()
        else setError(messageOf(e))
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- load once
  }, [])

  return (
    <section className="flex w-full max-w-2xl flex-col gap-4">
      <h2 className="text-xl font-semibold">My Interviews</h2>
      {error && (
        <p role="alert" className="text-red-700">
          {error}
        </p>
      )}
      {!interviews && !error && <p className="text-slate-500">Loading…</p>}
      {interviews?.length === 0 && (
        <p className="text-slate-500">No interviews yet. Start one from a resume above.</p>
      )}
      {interviews && interviews.length > 0 && (
        <ul className="divide-y divide-slate-200 rounded-lg border border-slate-200 bg-white">
          {interviews.map((interview) => (
            <li key={interview.id}>
              <a href={`#/interviews/${interview.id}`} className="flex items-center gap-3 p-3 hover:bg-slate-50">
                <span className="min-w-0 flex-1">
                  <span className="block truncate font-medium">{interview.jobTitle}</span>
                  <span className="text-sm text-slate-500">{new Date(interview.createdAt).toLocaleString()}</span>
                </span>
                <span className="text-sm text-slate-600">{statusLabels[interview.status]}</span>
                <span className="w-16 text-right font-semibold">
                  {interview.overallScore === null ? '–' : `${interview.overallScore} / 10`}
                </span>
              </a>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
