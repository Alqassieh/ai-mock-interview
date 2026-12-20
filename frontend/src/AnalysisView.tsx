import type { Interview } from './InterviewPage.tsx'
import { PageHeader } from './Layout.tsx'
import { Icon } from './ui.tsx'
import { btn } from './styles.ts'
import { formatTime } from './format.ts'

function Chips({ items, className, empty }: { items: string[]; className: string; empty: string }) {
  if (items.length === 0) return <p className="text-sm text-muted">{empty}</p>
  return (
    <ul className="flex flex-wrap gap-2">
      {items.map((item, index) => (
        <li key={index} className={`rounded-full border px-3 py-1 text-[13px] font-medium ${className}`}>
          {item}
        </li>
      ))}
    </ul>
  )
}

type Props = { interview: Interview; onStart: () => void }

export default function AnalysisView({ interview, onStart }: Props) {
  const { analysis, questionCount, secondsPerQuestion } = interview
  return (
    <>
      <PageHeader
        title={interview.jobTitle}
        subtitle={
          interview.job ? (
            <>
              Here’s how your resume reads for this role at <span className="font-semibold text-ink">{interview.job.company}</span>.{' '}
              <a href={interview.job.url} target="_blank" rel="noopener noreferrer" className="inline-flex items-center gap-1 font-medium text-brand hover:text-brand-hover">
                View posting
                <Icon name="external" className="size-3.5" />
              </a>
            </>
          ) : (
            'Here’s how your resume reads for this role.'
          )
        }
      />

      <div className="mt-10 grid gap-5 lg:grid-cols-[minmax(0,1fr)_320px]">
        <div className="flex flex-col gap-5">
          <section className="rounded-2xl border border-line p-6">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <h2 className="text-lg font-bold tracking-[-0.02em]">Summary</h2>
              <span className="rounded-full bg-brand-soft px-3 py-1 text-[13px] font-semibold text-brand">
                {analysis.experienceLevel}
              </span>
            </div>
            <p className="mt-3 text-[15px] leading-relaxed text-subtle">{analysis.summary}</p>
          </section>

          <section className="rounded-2xl border border-line p-6">
            <h2 className="mb-4 text-lg font-bold tracking-[-0.02em]">Skills</h2>
            <Chips items={analysis.skills} className="border-line bg-canvas text-ink" empty="None found" />
          </section>

          <div className="grid gap-5 sm:grid-cols-2">
            <section className="rounded-2xl border border-line p-6">
              <h2 className="mb-1 flex items-center gap-2 text-[15px] font-bold">
                <Icon name="check" className="size-4 text-good" />
                Matching keywords
              </h2>
              <p className="mb-4 text-[13px] text-muted">Already in your resume</p>
              <Chips items={analysis.matchingKeywords} className="border-good-line bg-good-bg text-good" empty="None found" />
            </section>
            <section className="rounded-2xl border border-line p-6">
              <h2 className="mb-1 flex items-center gap-2 text-[15px] font-bold">
                <Icon name="alert" className="size-4 text-okay" />
                Missing keywords
              </h2>
              <p className="mb-4 text-[13px] text-muted">Worth adding if they’re true for you</p>
              <Chips items={analysis.missingKeywords} className="border-okay-line bg-okay-bg text-okay" empty="Nothing major missing" />
            </section>
          </div>
        </div>

        <aside className="flex flex-col gap-5 self-start rounded-2xl bg-ink p-6 text-white lg:sticky lg:top-6">
          <h2 className="text-lg font-bold tracking-[-0.02em]">Ready when you are</h2>
          <ul className="flex flex-col gap-3 text-sm text-slate-300">
            <li className="flex gap-3"><Icon name="briefcase" className="mt-0.5 size-4 shrink-0 text-white" />Up to {questionCount} questions, one at a time</li>
            <li className="flex gap-3"><Icon name="followUp" className="mt-0.5 size-4 shrink-0 text-white" />Like a real interviewer, the AI may follow up on your answers</li>
            <li className="flex gap-3"><Icon name="clock" className="mt-0.5 size-4 shrink-0 text-white" />{formatTime(secondsPerQuestion)} minutes each. Your answer is sent when time runs out.</li>
            <li className="flex gap-3"><Icon name="arrowRight" className="mt-0.5 size-4 shrink-0 text-white" />No skipping or going back. The clock keeps running if you leave.</li>
          </ul>
          <button type="button" onClick={onStart} className={`${btn.primary} w-full`}>
            Start interview
          </button>
        </aside>
      </div>
    </>
  )
}
