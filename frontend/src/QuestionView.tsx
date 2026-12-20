import { useEffect, useRef, useState, type FormEvent } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import { formatTime } from './format.ts'
import type { Interview, InterviewStatus } from './InterviewPage.tsx'
import { FocusShell, SidebarLabel } from './Layout.tsx'
import { Alert, Avatar, Icon, Ring, Skeleton, Spinner, type User } from './ui.tsx'
import { btn } from './styles.ts'

type Question = {
  order: number
  questionCount: number
  text: string
  type: string
  isFollowUp: boolean
  secondsPerQuestion: number
  secondsLeft: number
}

type Props = {
  interview: Interview
  user: User
  onStatus: (status: InterviewStatus) => void
  onSessionExpired: () => void
}

const maxAnswerLength = 5000

function timerColor(secondsLeft: number) {
  if (secondsLeft <= 10) return '#EF4444'
  return secondsLeft <= 30 ? '#F59E0B' : '#2E5BFF'
}

export default function QuestionView({ interview, user, onStatus, onSessionExpired }: Props) {
  const interviewId = interview.id
  const [question, setQuestion] = useState<Question | null>(null)
  const [deadline, setDeadline] = useState(0)
  const [secondsLeft, setSecondsLeft] = useState(0)
  const [text, setText] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const textRef = useRef('') // the latest text, for the timer
  const submittingRef = useRef(false)

  // Keeps what was typed when the page is reloaded.
  const draftKey = (order: number) => `draft-${interviewId}-${order}`

  function changeText(order: number, value: string) {
    textRef.current = value
    setText(value)
    sessionStorage.setItem(draftKey(order), value)
  }

  function handleError(e: unknown) {
    if (e instanceof HttpError && e.status === 401) onSessionExpired()
    else setError(messageOf(e))
  }

  async function fetchQuestion(signal?: AbortSignal): Promise<Question> {
    const response = await request(`/api/interviews/${interviewId}/current`, { signal })
    return response.json()
  }

  function showQuestion(next: Question) {
    const draft = sessionStorage.getItem(draftKey(next.order)) ?? ''
    textRef.current = draft
    setText(draft)
    setDeadline(Date.now() + next.secondsLeft * 1000)
    setSecondsLeft(Math.ceil(next.secondsLeft))
    setQuestion(next)
  }

  async function submit(order: number) {
    if (submittingRef.current) return
    submittingRef.current = true
    setSubmitting(true)
    setError(null)
    try {
      const response = await request(`/api/interviews/${interviewId}/answers`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ order, text: textRef.current }),
      })
      sessionStorage.removeItem(draftKey(order))
      const { status } = await response.json()
      if (status === 'inProgress') showQuestion(await fetchQuestion())
      else onStatus(status)
    } catch (e) {
      handleError(e)
    } finally {
      submittingRef.current = false
      setSubmitting(false)
    }
  }

  useEffect(() => {
    const controller = new AbortController()
    fetchQuestion(controller.signal)
      .then(showQuestion)
      .catch((e) => {
        if (!controller.signal.aborted) handleError(e)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- load once, then after every answer
  }, [interviewId])

  useEffect(() => {
    if (!question) return
    const timer = window.setInterval(() => {
      const left = Math.max(0, Math.ceil((deadline - Date.now()) / 1000))
      setSecondsLeft(left)
      if (left === 0) {
        window.clearInterval(timer)
        submit(question.order)
      }
    }, 250)
    return () => window.clearInterval(timer)
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- one timer per question
  }, [question, deadline])

  function onSubmit(e: FormEvent) {
    e.preventDefault()
    if (question) submit(question.order)
  }

  function leave() {
    if (window.confirm('Leave the interview? The clock keeps running, and an unanswered question is sent when its time runs out.')) {
      window.location.hash = '#/'
    }
  }

  const count = question?.questionCount ?? interview.questionCount
  const current = question?.order ?? 1
  const timeIsUp = question !== null && secondsLeft === 0

  const sidebar = (
    <>
      <div>
        <SidebarLabel>Questions</SidebarLabel>
        <ol className="grid grid-cols-10 gap-1 md:grid-cols-4 md:gap-2">
          {Array.from({ length: count }, (_, i) => {
            const n = i + 1
            const state = n < current ? 'answered' : n === current ? 'current' : 'locked'
            return (
              <li
                key={n}
                aria-current={state === 'current' ? 'step' : undefined}
                aria-label={`Question ${n}, ${state}`}
                className={`flex h-7 items-center justify-center rounded-md border text-xs font-semibold md:h-10 md:rounded-[10px] md:text-sm ${
                  state === 'current'
                    ? 'border-brand bg-brand text-white'
                    : state === 'answered'
                      ? 'border-brand-line bg-brand-soft text-brand'
                      : 'border-line bg-white text-slate-400'
                }`}
              >
                {n}
              </li>
            )
          })}
        </ol>
        <ul className="mt-4 hidden flex-col gap-2 text-xs text-muted md:flex">
          <li className="flex items-center gap-2"><span className="size-2.5 rounded-[3px] border border-brand-line bg-brand-soft" />Answered</li>
          <li className="flex items-center gap-2"><span className="size-2.5 rounded-[3px] bg-brand" />Current</li>
          <li className="flex items-center gap-2"><span className="size-2.5 rounded-[3px] border border-line bg-white" />Locked</li>
        </ul>
      </div>
      <div className="mt-auto hidden md:block">
        <button type="button" onClick={leave} className={`${btn.secondary} h-10 w-full text-sm`}>
          <Icon name="logout" className="size-4" />
          Leave interview
        </button>
      </div>
    </>
  )

  return (
    <FocusShell
      sidebar={sidebar}
      topLeft={
        <span className="truncate text-[15px] font-semibold">
          {interview.jobTitle}
          {interview.job && <span className="font-normal text-muted"> · {interview.job.company}</span>}
        </span>
      }
      topRight={
        <>
          <button type="button" onClick={leave} className={`${btn.ghost} md:hidden`}>
            Leave
          </button>
          <span className="hidden md:block">
            <Avatar user={user} size={32} />
          </span>
        </>
      }
      progress={(current - 1) / count}
    >
      {!question && !error && (
        <div className="flex flex-col gap-4">
          <Skeleton className="h-5 w-40" />
          <Skeleton className="h-16" />
          <Skeleton className="mt-4 h-60" />
        </div>
      )}
      {!question && error && <Alert>{error}</Alert>}

      {question && (
        <form onSubmit={onSubmit} className="flex flex-col gap-7">
          <div className="flex items-start justify-between gap-8">
            <div className="flex min-w-0 flex-col gap-3.5">
              <div className="flex flex-wrap items-center gap-2.5">
                <span className="text-[13px] font-semibold text-muted">Question {question.order}</span>
                {question.isFollowUp ? (
                  <span className="inline-flex items-center gap-1.5 rounded-full border border-brand-line bg-white px-2.5 py-0.5 text-xs font-semibold text-brand">
                    <Icon name="followUp" className="size-3.5" />
                    Follow-up on your last answer
                  </span>
                ) : (
                  <span className="rounded-full bg-brand-soft px-2.5 py-0.5 text-xs font-semibold text-brand capitalize">
                    {question.type}
                  </span>
                )}
              </div>
              <h1 className="text-[22px] leading-[1.4] font-bold tracking-[-0.02em] sm:text-2xl">{question.text}</h1>
            </div>
            <div role="timer" aria-live="off">
              <Ring
                value={secondsLeft}
                max={question.secondsPerQuestion}
                size={84}
                stroke={6}
                color={timerColor(secondsLeft)}
                label={`${formatTime(secondsLeft)} left`}
              >
                <span className="text-lg font-bold tabular-nums">{formatTime(secondsLeft)}</span>
                <span className="text-[10px] font-medium text-muted">left</span>
              </Ring>
            </div>
          </div>

          <div className="flex flex-col gap-2">
            <label htmlFor="answer" className="text-sm font-semibold">
              Your answer
            </label>
            <textarea
              id="answer"
              key={question.order}
              autoFocus
              rows={9}
              maxLength={maxAnswerLength}
              value={text}
              disabled={submitting || timeIsUp}
              placeholder="Explain your reasoning the way you would to an interviewer."
              onChange={(e) => changeText(question.order, e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter' && (e.ctrlKey || e.metaKey) && text.trim()) {
                  e.preventDefault()
                  submit(question.order)
                }
              }}
              className="min-h-60 w-full resize-y rounded-2xl border border-slate-300 bg-white px-4.5 py-4 text-[15px] leading-relaxed placeholder:text-slate-400 focus:border-brand focus:ring-3 focus:ring-brand/15 focus:outline-none disabled:bg-canvas"
            />
            <div className="flex justify-between text-xs text-muted">
              <span>Ctrl + Enter to submit</span>
              <span className="tabular-nums">
                {text.length.toLocaleString()} / {maxAnswerLength.toLocaleString()}
              </span>
            </div>
          </div>

          {error && <Alert>{error}</Alert>}

          <div className="flex justify-end border-t border-line-soft pt-5">
            <button type="submit" disabled={submitting || (!text.trim() && !timeIsUp)} className={btn.primary}>
              {submitting ? (
                <>
                  <Spinner className="size-4 border-white/40 border-t-white" />
                  Interviewer is thinking…
                </>
              ) : (
                <>
                  Submit answer
                  <Icon name="arrowRight" className="size-4" />
                </>
              )}
            </button>
          </div>
        </form>
      )}
    </FocusShell>
  )
}
