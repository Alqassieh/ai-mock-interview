import { useEffect, useRef, useState, type FormEvent } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import { formatTime } from './format.ts'
import type { InterviewStatus } from './InterviewPage.tsx'

type Question = {
  order: number
  questionCount: number
  text: string
  type: string
  secondsPerQuestion: number
  secondsLeft: number
}

type Props = {
  interviewId: string
  onStatus: (status: InterviewStatus) => void
  onSessionExpired: () => void
}

const maxAnswerLength = 5000

export default function QuestionView({ interviewId, onStatus, onSessionExpired }: Props) {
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

  if (!question) {
    return error ? (
      <p role="alert" className="rounded-md border border-red-200 bg-red-50 p-3 text-red-700">
        {error}
      </p>
    ) : (
      <p className="text-slate-500">Loading…</p>
    )
  }

  function onSubmit(e: FormEvent) {
    e.preventDefault()
    if (question) submit(question.order)
  }

  const timeIsUp = secondsLeft === 0
  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-4">
      <div className="flex items-center justify-between">
        <p className="font-medium">
          Question {question.order} of {question.questionCount}
        </p>
        <p
          role="timer"
          className={`text-2xl font-semibold tabular-nums ${secondsLeft <= 15 ? 'text-red-700' : 'text-slate-800'}`}
        >
          {formatTime(secondsLeft)}
        </p>
      </div>
      <progress
        value={question.order - 1}
        max={question.questionCount}
        aria-label="Answered questions"
        className="w-full"
      />

      <section className="flex flex-col items-start gap-3 rounded-lg border border-slate-200 bg-white p-5">
        <span className="rounded-full bg-blue-100 px-3 py-1 text-sm text-blue-900 capitalize">{question.type}</span>
        <p className="text-lg">{question.text}</p>
      </section>

      <label className="text-sm font-medium">
        Your answer
        <textarea
          key={question.order}
          autoFocus
          rows={8}
          maxLength={maxAnswerLength}
          value={text}
          disabled={submitting || timeIsUp}
          onChange={(e) => changeText(question.order, e.target.value)}
          className="mt-1 block w-full rounded-md border border-slate-300 bg-white p-3 text-base font-normal disabled:bg-slate-100"
        />
      </label>

      {error && (
        <p role="alert" className="rounded-md border border-red-200 bg-red-50 p-3 text-red-700">
          {error}
        </p>
      )}
      <div className="flex items-center justify-between">
        <span className="text-sm text-slate-500">
          {text.length} / {maxAnswerLength}
        </span>
        <button
          type="submit"
          disabled={submitting || (!text.trim() && !timeIsUp)}
          className="cursor-pointer rounded-md bg-blue-700 px-4 py-2 text-white hover:bg-blue-800 disabled:cursor-default disabled:opacity-50"
        >
          {submitting ? 'Submitting…' : 'Submit answer'}
        </button>
      </div>
    </form>
  )
}
