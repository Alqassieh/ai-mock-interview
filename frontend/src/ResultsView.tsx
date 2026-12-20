import { useEffect, useState } from 'react'
import { request } from './api.ts'
import type { Interview } from './InterviewPage.tsx'
import { FocusShell, SidebarLabel } from './Layout.tsx'
import { Avatar, Icon, Ring, Skeleton, type User } from './ui.tsx'
import { btn, toneClasses, toneOf } from './styles.ts'

type Results = {
  summary: { overallScore: number; summary: string; strengths: string[]; improvements: string[] }
  questions: {
    order: number
    type: string
    text: string
    answer: string
    timedOut: boolean
    score: number
    feedback: string
    strengths: string[]
    missing: string[]
    keyAnswer: string
    topicIndex: number
    isFollowUp: boolean
  }[]
}

function headline(score: number) {
  if (score >= 8) return 'Strong interview. You’re close to ready.'
  if (score >= 6) return 'Solid interview, a few gaps to close'
  if (score >= 4) return 'A fair start, with clear things to work on'
  return 'Keep practicing. The feedback below shows where to start.'
}

function Points({ items, kind }: { items: string[]; kind: 'good' | 'miss' }) {
  if (items.length === 0) return <p className="text-sm text-muted">Nothing to note.</p>
  return (
    <ul className="flex flex-col gap-2.5">
      {items.map((item, index) => (
        <li key={index} className="flex gap-2.5 text-sm leading-relaxed text-subtle">
          <Icon
            name={kind === 'good' ? 'check' : 'alert'}
            className={`mt-0.5 size-4 shrink-0 ${kind === 'good' ? 'text-good' : 'text-okay'}`}
          />
          {item}
        </li>
      ))}
    </ul>
  )
}

type Props = { interview: Interview; user: User; onError: (e: unknown) => void }

export default function ResultsView({ interview, user, onError }: Props) {
  const [results, setResults] = useState<Results | null>(null)
  const [selected, setSelected] = useState(0) // 0 = overview, n = question n

  useEffect(() => {
    const controller = new AbortController()
    request(`/api/interviews/${interview.id}/results`, { signal: controller.signal })
      .then(async (response) => setResults(await response.json()))
      .catch((e) => {
        if (!controller.signal.aborted) onError(e)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- load once per interview
  }, [interview.id])

  function go(n: number) {
    setSelected(n)
    window.scrollTo({ top: 0 })
  }

  const count = results?.questions.length ?? interview.questionCount
  const question = results && selected > 0 ? results.questions[selected - 1] : null

  const sidebar = (
    <>
      <button
        type="button"
        onClick={() => go(0)}
        aria-current={selected === 0 ? 'page' : undefined}
        className={`flex h-9 cursor-pointer items-center gap-2.5 self-start rounded-[10px] border px-3.5 text-sm font-semibold transition-colors md:h-10 md:self-stretch ${
          selected === 0 ? 'border-brand bg-brand text-white' : 'border-line bg-white text-ink hover:bg-canvas'
        }`}
      >
        <Icon name="grid" className="size-4" />
        Overview
      </button>
      <div>
        <SidebarLabel>Questions</SidebarLabel>
        <div className="grid grid-cols-10 gap-1 md:grid-cols-4 md:gap-2">
          {Array.from({ length: count }, (_, i) => {
            const n = i + 1
            const q = results?.questions[i]
            const t = q ? toneClasses[toneOf(q.score)] : null
            const active = selected === n
            return (
              <button
                key={n}
                type="button"
                disabled={!q}
                onClick={() => go(n)}
                aria-current={active ? 'page' : undefined}
                aria-label={q ? `Question ${n}${q.isFollowUp ? ', follow-up' : ''}, score ${q.score} of 10` : `Question ${n}`}
                className={`relative h-8 cursor-pointer rounded-md border text-xs font-semibold transition-colors md:h-10 md:rounded-[10px] md:text-sm ${
                  active ? 'border-brand bg-brand text-white' : t ? `${t.line} ${t.bg} ${t.text}` : 'border-line bg-white text-slate-400'
                }`}
              >
                {n}
                {q?.isFollowUp && (
                  <Icon name="followUp" className="absolute top-0.5 right-0.5 size-2.5 opacity-70" />
                )}
              </button>
            )
          })}
        </div>
        <ul className="mt-4 hidden flex-col gap-2 text-xs text-muted md:flex">
          <li className="flex items-center gap-2"><span className="size-2.5 rounded-[3px] border border-good-line bg-good-bg" />Strong (7–10)</li>
          <li className="flex items-center gap-2"><span className="size-2.5 rounded-[3px] border border-okay-line bg-okay-bg" />Okay (4–6)</li>
          <li className="flex items-center gap-2"><span className="size-2.5 rounded-[3px] border border-weak-line bg-weak-bg" />Weak (0–3)</li>
          {results?.questions.some((q) => q.isFollowUp) && (
            <li className="flex items-center gap-2"><Icon name="followUp" className="size-2.5" />Follow-up question</li>
          )}
        </ul>
      </div>
      <div className="mt-auto hidden md:block">
        <a href="#/" className={`${btn.secondary} h-10 w-full text-sm`}>
          Back to dashboard
        </a>
      </div>
    </>
  )

  return (
    <FocusShell
      sidebar={sidebar}
      topLeft={
        <>
          <span className="truncate text-[15px] font-semibold">
            {interview.jobTitle}
            {interview.job && <span className="font-normal text-muted"> · {interview.job.company}</span>}
          </span>
          <span className="rounded-full bg-good-bg px-2.5 py-0.5 text-xs font-semibold text-good">Completed</span>
        </>
      }
      topRight={
        <>
          <a href="#/" className={`${btn.ghost} md:hidden`}>
            Dashboard
          </a>
          <span className="hidden md:block">
            <Avatar user={user} size={32} />
          </span>
        </>
      }
    >
      {!results && (
        <div className="flex items-center gap-8">
          <Skeleton className="size-[132px] rounded-full" />
          <div className="flex flex-1 flex-col gap-3">
            <Skeleton className="h-4 w-28" />
            <Skeleton className="h-8 w-80" />
            <Skeleton className="h-4" />
          </div>
        </div>
      )}

      {results && selected === 0 && (
        <div className="flex flex-col gap-9">
          <div className="flex flex-wrap items-center gap-8">
            <Ring
              value={results.summary.overallScore}
              max={10}
              size={132}
              stroke={10}
              color={toneClasses[toneOf(results.summary.overallScore)].stroke}
              label={`Overall score ${results.summary.overallScore} out of 10`}
            >
              <span className="text-[34px] leading-none font-extrabold tracking-[-0.03em]">{results.summary.overallScore}</span>
              <span className="mt-1 text-xs text-muted">out of 10</span>
            </Ring>
            <div className="min-w-0 flex-[1_1_300px]">
              <p className="text-[13px] font-semibold text-muted">Overall result</p>
              <h1 className="mt-1.5 mb-2.5 text-[28px] leading-tight font-bold tracking-[-0.03em]">
                {headline(results.summary.overallScore)}
              </h1>
              <p className="text-[15px] leading-relaxed text-subtle">{results.summary.summary}</p>
            </div>
          </div>
          <div className="grid gap-4 sm:grid-cols-2">
            <section className="rounded-2xl border border-line p-6">
              <h2 className="mb-4 flex items-center gap-2 text-[15px] font-bold">
                <Icon name="check" className="size-[18px] text-good" />
                Strengths
              </h2>
              <Points items={results.summary.strengths} kind="good" />
            </section>
            <section className="rounded-2xl border border-line p-6">
              <h2 className="mb-4 flex items-center gap-2 text-[15px] font-bold">
                <Icon name="alert" className="size-[18px] text-okay" />
                To improve
              </h2>
              <Points items={results.summary.improvements} kind="miss" />
            </section>
          </div>
          <div className="flex flex-wrap gap-3">
            <button type="button" onClick={() => go(1)} className={btn.primary}>
              Review question by question
              <Icon name="arrowRight" className="size-4" />
            </button>
            {interview.job && (
              <a href={interview.job.url} target="_blank" rel="noopener noreferrer" className={btn.secondary}>
                Apply at {interview.job.company}
                <Icon name="external" className="size-4" />
              </a>
            )}
          </div>
        </div>
      )}

      {question && (
        <div className="flex flex-col gap-6">
          <div className="flex items-start justify-between gap-6">
            <div className="flex min-w-0 flex-col gap-3">
              <div className="flex flex-wrap items-center gap-2.5">
                <span className="text-[13px] font-semibold text-muted">
                  Question {question.order} of {count}
                </span>
                {question.isFollowUp ? (
                  <span className="inline-flex items-center gap-1.5 rounded-full border border-brand-line bg-white px-2.5 py-0.5 text-xs font-semibold text-brand">
                    <Icon name="followUp" className="size-3.5" />
                    Follow-up to question {question.order - 1}
                  </span>
                ) : (
                  <span className="rounded-full bg-brand-soft px-2.5 py-0.5 text-xs font-semibold text-brand capitalize">
                    {question.type}
                  </span>
                )}
                {question.timedOut && (
                  <span className="rounded-full bg-okay-bg px-2.5 py-0.5 text-xs font-semibold text-okay">Sent when time ran out</span>
                )}
              </div>
              <h1 className="text-[22px] leading-[1.4] font-bold tracking-[-0.02em] sm:text-2xl">{question.text}</h1>
            </div>
            {(() => {
              const t = toneClasses[toneOf(question.score)]
              return (
                <span className={`shrink-0 rounded-full border px-3.5 py-1.5 text-[15px] font-bold ${t.line} ${t.bg} ${t.text}`}>
                  {question.score}/10
                </span>
              )
            })()}
          </div>

          {(() => {
            const t = toneClasses[toneOf(question.score)]
            return (
              <div className={`rounded-2xl border px-5 py-4.5 ${t.line} ${t.bg}`}>
                <p className={`mb-2 text-[13px] font-bold ${t.text}`}>Your answer</p>
                <p className="text-[15px] leading-relaxed break-words whitespace-pre-wrap text-ink">
                  {question.answer || <span className="text-muted italic">No answer</span>}
                </p>
              </div>
            )
          })()}

          <div>
            <h2 className="mb-2 text-[15px] font-bold">Feedback</h2>
            <p className="text-[15px] leading-relaxed text-subtle">{question.feedback}</p>
          </div>

          <div className="grid gap-6 sm:grid-cols-2">
            <div>
              <h3 className="mb-3 text-[13px] font-bold">What you covered</h3>
              <Points items={question.strengths} kind="good" />
            </div>
            <div>
              <h3 className="mb-3 text-[13px] font-bold">What was missing</h3>
              <Points items={question.missing} kind="miss" />
            </div>
          </div>

          <div className="rounded-2xl border border-good-line bg-[#F0FDF4] px-5 py-4.5">
            <p className="mb-2 text-[13px] font-bold text-good">Key answer</p>
            <p className="text-[15px] leading-relaxed text-ink">{question.keyAnswer}</p>
          </div>

          <div className="flex justify-between border-t border-line-soft pt-5">
            <button type="button" onClick={() => go(selected - 1)} className={btn.secondary}>
              <Icon name="arrowLeft" className="size-4" />
              {selected === 1 ? 'Overview' : 'Previous'}
            </button>
            {selected < count && (
              <button type="button" onClick={() => go(selected + 1)} className={btn.primary}>
                Next
                <Icon name="arrowRight" className="size-4" />
              </button>
            )}
          </div>
        </div>
      )}
    </FocusShell>
  )
}
