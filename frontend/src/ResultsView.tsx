import { useEffect, useState } from 'react'
import { request } from './api.ts'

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
  }[]
}

function scoreColor(score: number): string {
  if (score >= 7) return 'text-green-700'
  return score >= 4 ? 'text-amber-700' : 'text-red-700'
}

function Points({ title, items }: { title: string; items: string[] }) {
  if (items.length === 0) return null
  return (
    <div>
      <h4 className="text-sm font-medium text-slate-600">{title}</h4>
      <ul className="list-disc pl-5">
        {items.map((item, index) => (
          <li key={index}>{item}</li>
        ))}
      </ul>
    </div>
  )
}

export default function ResultsView({ interviewId, onError }: { interviewId: string; onError: (e: unknown) => void }) {
  const [results, setResults] = useState<Results | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    request(`/api/interviews/${interviewId}/results`, { signal: controller.signal })
      .then(async (response) => setResults(await response.json()))
      .catch((e) => {
        if (!controller.signal.aborted) onError(e)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- load once per interview
  }, [interviewId])

  if (!results) return <p className="text-slate-500">Loading…</p>

  const { summary, questions } = results
  return (
    <>
      <section className="flex flex-col gap-4 rounded-lg border border-slate-200 bg-white p-6">
        <p className="text-center">
          <span className={`text-6xl font-bold ${scoreColor(summary.overallScore)}`}>{summary.overallScore}</span>
          <span className="text-2xl text-slate-500"> / 10</span>
          <span className="block text-sm text-slate-600">Overall score</span>
        </p>
        <p>{summary.summary}</p>
        <Points title="Top strengths" items={summary.strengths} />
        <Points title="Areas to improve" items={summary.improvements} />
      </section>

      <section className="flex flex-col gap-3">
        <h3 className="text-lg font-semibold">Question by question</h3>
        {questions.map((question) => (
          <details key={question.order} className="group rounded-lg border border-slate-200 bg-white">
            <summary className="flex cursor-pointer items-start gap-3 p-4">
              <span className="font-semibold text-slate-500">{question.order}.</span>
              <span className="flex-1">
                {question.text}
                <span className="mt-1 block text-sm text-slate-500">
                  <span className="capitalize">{question.type}</span>
                  {question.timedOut && <span className="text-amber-700"> · Submitted too late</span>}
                </span>
              </span>
              <span className={`font-semibold whitespace-nowrap ${scoreColor(question.score)}`}>
                {question.score} / 10
              </span>
              <span aria-hidden="true" className="text-slate-500 transition-transform group-open:rotate-180">
                ▾
              </span>
            </summary>
            <div className="flex flex-col gap-4 border-t border-slate-200 p-4">
              <div>
                <h4 className="text-sm font-medium text-slate-600">Your answer</h4>
                <p className="break-words whitespace-pre-wrap">{question.answer || '(no answer)'}</p>
              </div>
              <div>
                <h4 className="text-sm font-medium text-slate-600">Feedback</h4>
                <p>{question.feedback}</p>
              </div>
              <Points title="Strengths" items={question.strengths} />
              <Points title="Missing" items={question.missing} />
              <div className="rounded-md bg-blue-50 p-3">
                <h4 className="text-sm font-medium text-blue-900">Key answer</h4>
                <p>{question.keyAnswer}</p>
              </div>
            </div>
          </details>
        ))}
      </section>
    </>
  )
}
