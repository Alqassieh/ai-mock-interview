import { useEffect, useState } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import type { InterviewStatus } from './InterviewPage.tsx'
import { ChartCard, ScoreTrend, TypeBars, tableClass, type TrendPoint, type TypeAverage } from './Charts.tsx'
import { PageHeader } from './Layout.tsx'
import { Alert, EmptyState, Icon, ScoreBadge, Skeleton, type User } from './ui.tsx'
import { btn } from './styles.ts'

type InterviewListItem = {
  id: string
  jobTitle: string
  status: InterviewStatus
  createdAt: string
  overallScore: number | null
  job?: { company: string } | null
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

const columns = 'grid grid-cols-[minmax(0,1fr)_56px_20px] items-center gap-3 sm:grid-cols-[minmax(0,1fr)_140px_150px_64px_20px] sm:gap-4'

export default function Dashboard({ user, onSessionExpired }: { user: User; onSessionExpired: () => void }) {
  const [interviews, setInterviews] = useState<InterviewListItem[] | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [attempt, setAttempt] = useState(0)
  const [byType, setByType] = useState<TypeAverage[] | null>(null)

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

  // Average score per question type, from the most recent completed interviews.
  useEffect(() => {
    if (!interviews) return
    const recent = interviews.filter((i) => i.status === 'completed').slice(0, 10)
    if (recent.length === 0) return
    const controller = new AbortController()
    Promise.all(
      recent.map((i) =>
        request(`/api/interviews/${i.id}/results`, { signal: controller.signal })
          .then((r) => r.json() as Promise<{ questions: { type: string; score: number }[] }>)
          .catch(() => ({ questions: [] })),
      ),
    ).then((all) => {
      if (controller.signal.aborted) return
      const sums = new Map<string, { total: number; count: number }>()
      for (const { questions } of all) {
        for (const q of questions) {
          const key = q.type.toLowerCase()
          const s = sums.get(key) ?? { total: 0, count: 0 }
          s.total += q.score
          s.count += 1
          sums.set(key, s)
        }
      }
      setByType(
        [...sums.entries()]
          .map(([type, s]) => ({ type, average: round1(s.total / s.count), count: s.count }))
          .sort((a, b) => b.count - a.count),
      )
    })
    return () => controller.abort()
  }, [interviews])

  const scores = (interviews ?? []).flatMap((i) => (i.status === 'completed' && i.overallScore !== null ? [i.overallScore] : []))
  const stats = [
    { label: 'Interviews completed', value: scores.length },
    { label: 'Average score', value: scores.length ? round1(scores.reduce((a, b) => a + b, 0) / scores.length) : '–' },
    { label: 'Best score', value: scores.length ? Math.max(...scores) : '–' },
    { label: 'In progress', value: (interviews ?? []).filter((i) => i.status === 'inProgress' || i.status === 'ready').length },
  ]
  // No completed interviews means nothing to fetch: show an empty breakdown.
  const typeData = scores.length === 0 ? [] : byType
  const firstName = user.name.trim().split(/\s+/)[0]
  const trend: TrendPoint[] = (interviews ?? [])
    .flatMap((i) =>
      i.status === 'completed' && i.overallScore !== null
        ? [{ id: i.id, title: i.jobTitle, date: new Date(i.createdAt), score: i.overallScore }]
        : [],
    )
    .sort((a, b) => a.date.getTime() - b.date.getTime())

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
        className="mt-10 grid grid-cols-2 gap-x-6 gap-y-8 border-t border-line pt-8 md:grid-cols-4"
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

      {interviews && trend.length > 0 && (
        <section className="mt-14">
          <h2 className="mb-5 text-xl font-bold tracking-[-0.02em]">Your progress</h2>
          <div className="grid gap-5 lg:grid-cols-[minmax(0,1.7fr)_minmax(0,1fr)]">
            <ChartCard
              title="Score over time"
              subtitle={trend.length > 1 ? 'Overall score per interview, out of 10' : 'Finish another interview to see your trend'}
              table={
                <table className={tableClass}>
                  <thead>
                    <tr><th>Date</th><th>Role</th><th className="text-right">Score</th></tr>
                  </thead>
                  <tbody>
                    {[...trend].reverse().map((p) => (
                      <tr key={p.id}>
                        <td className="text-muted">{dateFormat.format(p.date)}</td>
                        <td className="max-w-48 truncate font-medium">{p.title}</td>
                        <td className="text-right font-bold tabular-nums">{p.score}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              }
            >
              <ScoreTrend points={trend} />
            </ChartCard>
            <ChartCard
              title="By question type"
              subtitle="Average across recent interviews"
              table={
                <table className={tableClass}>
                  <thead>
                    <tr><th>Type</th><th className="text-right">Average</th><th className="text-right">Questions</th></tr>
                  </thead>
                  <tbody>
                    {(typeData ?? []).map((d) => (
                      <tr key={d.type}>
                        <td className="font-medium capitalize">{d.type}</td>
                        <td className="text-right font-bold tabular-nums">{d.average}</td>
                        <td className="text-right text-muted tabular-nums">{d.count}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              }
            >
              {typeData === null ? (
                <div className="flex flex-col gap-4">
                  {[0, 1, 2].map((i) => <Skeleton key={i} className="h-9" />)}
                </div>
              ) : typeData.length === 0 ? (
                <p className="text-sm text-muted">No question scores yet.</p>
              ) : (
                <TypeBars data={typeData} />
              )}
            </ChartCard>
          </div>
        </section>
      )}

      <section className="mt-14">
        <h2 className="mb-5 text-xl font-bold tracking-[-0.02em]">Your interviews</h2>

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
            <div>
              <div className={`${columns} border-b border-line bg-canvas px-5 py-3 text-[13px] font-medium text-muted`}>
                <span>Role</span>
                <span className="hidden sm:block">Date</span>
                <span className="hidden sm:block">Status</span>
                <span className="text-right">Score</span>
                <span />
              </div>
              <ul>
                {interviews.map((interview) => {
                  const s = statusLabels[interview.status]
                  return (
                    <li key={interview.id} className="border-b border-line-soft last:border-b-0">
                      <a href={`#/interviews/${interview.id}`} className={`${columns} px-5 py-4 hover:bg-canvas`}>
                        <span className="flex min-w-0 flex-col">
                          <span className="truncate text-[15px] font-semibold">{interview.jobTitle}</span>
                          <span className="truncate text-[13px] text-muted">
                            {interview.job?.company}
                            {/* On phones the date and status columns are hidden, so they go here. */}
                            <span className="sm:hidden">
                              {interview.job ? ' · ' : ''}
                              {dateFormat.format(new Date(interview.createdAt))} · <span className={s.text}>{s.label}</span>
                            </span>
                          </span>
                        </span>
                        <span className="hidden text-sm text-muted sm:block">{dateFormat.format(new Date(interview.createdAt))}</span>
                        <span className={`hidden items-center gap-2 text-[13px] font-medium sm:flex ${s.text}`}>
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
