import type { Interview } from './InterviewPage.tsx'
import { formatTime } from './format.ts'

function Tags({ title, items, className }: { title: string; items: string[]; className: string }) {
  return (
    <div>
      <h3 className="mb-2 text-sm font-medium text-slate-600">{title}</h3>
      {items.length === 0 && <p className="text-sm text-slate-500">None found</p>}
      <ul className="flex flex-wrap gap-2">
        {items.map((item, index) => (
          <li key={index} className={`rounded-full px-3 py-1 text-sm ${className}`}>
            {item}
          </li>
        ))}
      </ul>
    </div>
  )
}

type Props = { interview: Interview; onStart: () => void }

export default function AnalysisView({ interview, onStart }: Props) {
  const { analysis, questionCount, secondsPerQuestion } = interview
  return (
    <>
      <section className="flex flex-col gap-4 rounded-lg border border-slate-200 bg-white p-5">
        <h3 className="text-lg font-semibold">Resume analysis</h3>
        <p>{analysis.summary}</p>
        <p>
          <span className="text-sm font-medium text-slate-600">Experience level: </span>
          {analysis.experienceLevel}
        </p>
        <Tags title="Skills" items={analysis.skills} className="bg-slate-100 text-slate-800" />
        <Tags title="Matching keywords" items={analysis.matchingKeywords} className="bg-green-100 text-green-900" />
        <Tags title="Missing keywords" items={analysis.missingKeywords} className="bg-amber-100 text-amber-900" />
      </section>

      <section className="flex flex-col items-start gap-3 rounded-lg border border-blue-200 bg-blue-50 p-5">
        <h3 className="text-lg font-semibold">Ready?</h3>
        <p>
          You get {questionCount} questions, one at a time, with {formatTime(secondsPerQuestion)} minutes each. You
          can't skip a question or go back. The clock keeps running if you leave the page, and your answer is
          submitted when it reaches zero.
        </p>
        <button
          type="button"
          onClick={onStart}
          className="cursor-pointer rounded-md bg-blue-700 px-4 py-2 text-white hover:bg-blue-800"
        >
          Start interview
        </button>
      </section>
    </>
  )
}
