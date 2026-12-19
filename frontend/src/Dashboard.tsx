import { useEffect, useState } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import type { InterviewStatus } from './InterviewPage.tsx'
import { PageHeader } from './Layout.tsx'
import { Alert, EmptyState, Icon, ScoreBadge, Skeleton, type User } from './ui.tsx'
import { btn } from './styles.ts'

type InterviewListItem = {
  id: string
  jobTitle: string
  status: InterviewStatus
  createdAt: string
  overallScore: number | null
}

const statusLabels: Record<InterviewStatus, { label: string; dot: string; text: string }> = {
  ready: { label: 'Not started', dot: 'bg-slate-400', text: 'text-muted' },
  inProgress: { label: 'In progress', dot: 'bg-brand', text: 'text-brand' },
  evaluating: { label: 'Evaluating', dot: 'bg-amber-500', text: 'text-okay' },
  evaluationFailed: { label: 'Evaluation failed', dot: 'bg-red-500', text: 'text-weak' },
  completed: { label: 'Completed', dot: 'bg-emerald-500', text: 'text-good' },
}

const dateFormat = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric', year: 'numeric' })

function round1(n: number) {
  return Math.round(n * 10) / 10
}

const columns = 'grid grid-cols-[minmax(0,1fr)_140px_150px_64px_20px] items-center gap-4'

export default function Dashboard({ user, onSessionExpired }: { user: User; onSessionExpired: () => void }) {
  const [interviews, setInterviews] = useState<InterviewListItem[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [attempt, setAttempt] = useState(0)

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
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- reload only on retry
  }, [attempt])

  const scores = (interviews ?? []).flatMap((i) => (i.status === 'completed' && i.overallScore !== null ? [i.overallScore] : []))
  const stats = [
    { label: 'Interviews completed', value: scores.length },
    { label: 'Average score', value: scores.length ? round1(scores.reduce((a, b) => a + b, 0) / scores.length) : '–' },
    { label: 'Best score', value: scores.length ? Math.max(...scores) : '–' },
    { label: 'In progress', value: (interviews ?? []).filter((i) => i.status === 'inProgress' || i.status === 'ready').length },
  ]
  const firstName = user.name.trim().split(/\s+/)[0]

  return (
    <>
      <PageHeader
        title="Dashboard"
        subtitle={`Welcome back, ${firstName}. Ready for your next practice round?`}
        action={
          <a href="#/new" className={btn.primary}>
            <Icon name="plus" className="size-4" />
            New interview
          </a>
        }
      />

      <section
        aria-label="Your stats"
        className="mt-12 grid grid-cols-2 gap-x-6 gap-y-8 border-t border-line pt-8 md:grid-cols-4"
      >
        {stats.map((s) => (
          <div key={s.label}>
            {interviews ? (
              <p className="text-[40px] leading-none font-bold tracking-[-0.03em] tabular-nums">{s.value}</p>
            ) : (
              <Skeleton className="h-10 w-16" />
            )}
            <p className="mt-2.5 text-[13px] text-muted">{s.label}</p>
          </div>
        ))}
      </section>

      <section className="mt-16">
        <h2 className="mb-4 text-xl font-bold tracking-[-0.02em]">Your interviews</h2>

        {error && <Alert onRetry={() => { setError(null); setAttempt((a) => a + 1) }}>{error}</Alert>}

        {!interviews && !error && (
          <div className="flex flex-col gap-2">
            {[0, 1, 2].map((i) => (
              <Skeleton key={i} className="h-16 w-full" />
            ))}
          </div>
        )}

        {interviews?.length === 0 && (
          <EmptyState
            icon="briefcase"
            title="No interviews yet. Upload a resume and run your first practice round."
            action={
              <a href="#/new" className={btn.primary}>
                Start your first interview
              </a>
            }
          />
        )}

        {interviews && interviews.length > 0 && (
          <div className="overflow-x-auto rounded-2xl border border-line">
            <div className="min-w-[620px]">
              <div className={`${columns} border-b border-line bg-canvas px-5 py-3 text-[13px] font-medium text-muted`}>
                <span>Role</span>
                <span>Date</span>
                <span>Status</span>
                <span className="text-right">Score</span>
                <span />
              </div>
              <ul>
                {interviews.map((interview) => {
                  const s = statusLabels[interview.status]
                  return (
                    <li key={interview.id} className="border-b border-line-soft last:border-b-0">
                      <a href={`#/interviews/${interview.id}`} className={`${columns} px-5 py-4 hover:bg-canvas`}>
                        <span className="truncate text-[15px] font-semibold">{interview.jobTitle}</span>
                        <span className="text-sm text-muted">{dateFormat.format(new Date(interview.createdAt))}</span>
                        <span className={`flex items-center gap-2 text-[13px] font-medium ${s.text}`}>
                          <span className={`size-1.5 rounded-full ${s.dot}`} />
                          {s.label}
                        </span>
                        <span className="text-right">
                          <ScoreBadge score={interview.status === 'completed' ? interview.overallScore : null} />
                        </span>
                        <Icon name="chevronRight" className="size-[18px] text-slate-400" />
                      </a>
                    </li>
                  )
                })}
              </ul>
            </div>
          </div>
        )}
      </section>
    </>
  )
}
