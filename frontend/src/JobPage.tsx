import { useEffect, useState } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import { FitRing, SponsorshipBadge } from './FindJobsPage.tsx'
import { loadSearch, timeAgo, type FitReport, type JobDetail } from './jobs.ts'
import { AnalyzingScreen } from './Layout.tsx'
import { btn } from './styles.ts'
import { Alert, CompanyMark, Icon, Skeleton, Spinner } from './ui.tsx'
import type { Resume } from './upload.ts'

function List({ items, kind }: { items: string[]; kind: 'good' | 'gap' | 'tip' }) {
  if (items.length === 0) return <p className="text-sm text-muted">Nothing to note.</p>
  const icon = kind === 'good' ? 'check' : kind === 'gap' ? 'alert' : 'sparkles'
  const color = kind === 'good' ? 'text-good' : kind === 'gap' ? 'text-okay' : 'text-brand'
  return (
    <ul className="flex flex-col gap-2.5">
      {items.map((t, i) => (
        <li key={i} className="flex gap-2.5 text-sm leading-relaxed text-subtle">
          <Icon name={icon} className={`mt-0.5 size-4 shrink-0 ${color}`} />
          {t}
        </li>
      ))}
    </ul>
  )
}

export default function JobPage({
  id,
  resumeId: initialResumeId,
  onSessionExpired,
}: {
  id: string
  resumeId?: string
  onSessionExpired: () => void
}) {
  const [resumeId, setResumeId] = useState(initialResumeId ?? loadSearch().resumeId ?? '')
  const [resumes, setResumes] = useState<Resume[] | null>(null)
  const [job, setJob] = useState<JobDetail | null>(null)
  const [fit, setFit] = useState<FitReport | null>(null)
  const [fitError, setFitError] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [expanded, setExpanded] = useState(false)
  const [starting, setStarting] = useState(false)

  function handleError(e: unknown, set = setError) {
    if (e instanceof HttpError && e.status === 401) onSessionExpired()
    else if (e instanceof HttpError && e.status === 404) set('This job was not found. It may have been taken down.')
    else set(messageOf(e))
  }

  useEffect(() => {
    const controller = new AbortController()
    request('/api/resumes', { signal: controller.signal })
      .then(async (r) => {
        const list: Resume[] = await r.json()
        setResumes(list)
        setResumeId((cur) => (cur && list.some((x) => x.id === cur) ? cur : list[0]?.id ?? ''))
      })
      .catch((e) => {
        if (!controller.signal.aborted) handleError(e)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- load once
  }, [])

  // The job, scored against the chosen resume.
  useEffect(() => {
    if (!resumes) return
    const controller = new AbortController()
    // Same inputs as the list, so the job shows the same fit score it had there.
    const search = loadSearch()
    const params = new URLSearchParams()
    if (resumeId) params.set('resumeId', resumeId)
    if (search.title) params.set('title', search.title)
    if (search.needsSponsorship) params.set('needsSponsorship', 'true')
    request(`/api/jobs/${id}?${params}`, { signal: controller.signal })
      .then(async (r) => setJob(await r.json()))
      .catch((e) => {
        if (!controller.signal.aborted) handleError(e)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- when the job or resume changes
  }, [id, resumeId, resumes])

  // The AI fit report: generated once per resume and job, then cached by the server.
  useEffect(() => {
    if (!resumeId || !job) return
    const controller = new AbortController()
    request(`/api/jobs/${id}/fit?resumeId=${resumeId}`, { method: 'POST', signal: controller.signal })
      .then(async (r) => setFit(await r.json()))
      .catch((e) => {
        if (!controller.signal.aborted) handleError(e, setFitError)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- once per job and resume
  }, [id, resumeId, job?.id])

  async function practice() {
    if (!job || !resumeId) return
    setStarting(true)
    setError(null)
    try {
      const r = await request('/api/interviews', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ resumeId, jobId: job.id }),
      })
      const { id: interviewId } = await r.json()
      window.location.hash = `#/interviews/${interviewId}`
    } catch (e) {
      handleError(e)
      setStarting(false)
    }
  }

  if (starting && job) {
    return (
      <AnalyzingScreen
        forWhat={
          <>
            <span className="font-semibold text-ink">{job.title}</span> at <span className="font-semibold text-ink">{job.company}</span>
          </>
        }
      />
    )
  }

  return (
    <>
      <a href="#/jobs" className="mb-8 inline-flex items-center gap-2 text-sm font-medium text-muted hover:text-ink">
        <Icon name="arrowLeft" className="size-4" />
        Find jobs
      </a>

      {error && <Alert>{error}</Alert>}

      {!job && !error && (
        <div className="flex gap-5">
          <Skeleton className="size-14 rounded-xl" />
          <div className="flex flex-1 flex-col gap-3">
            <Skeleton className="h-4 w-32" />
            <Skeleton className="h-9 w-96" />
            <Skeleton className="h-4 w-72" />
          </div>
        </div>
      )}

      {job && (
        <>
          <header className="flex flex-wrap items-start gap-5">
            <CompanyMark name={job.company} size={56} />
            <div className="min-w-0 flex-[1_1_360px]">
              <p className="text-sm font-semibold text-subtle">{job.company}</p>
              <h1 className="mt-1 text-[28px] leading-tight font-bold tracking-[-0.03em] sm:text-[32px]">{job.title}</h1>
              <p className="mt-2 flex flex-wrap items-center gap-x-3 gap-y-1 text-sm text-muted">
                <span className="inline-flex items-center gap-1">
                  <Icon name="mapPin" className="size-4" />
                  {job.isRemote ? `Remote · ${job.location}` : job.location}
                </span>
                <span>Posted {timeAgo(job.postedAt)}</span>
                {job.salary && <span>{job.salary}</span>}
              </p>
            </div>
            <div className="flex flex-wrap gap-3">
              <a href={job.url} target="_blank" rel="noopener noreferrer" className={btn.secondary}>
                View posting
                <Icon name="external" className="size-4" />
              </a>
              <button type="button" onClick={practice} disabled={!resumeId} className={btn.primary}>
                <Icon name="sparkles" className="size-4" />
                Practice interview for this job
              </button>
            </div>
          </header>

          <div className="mt-10 grid gap-5 lg:grid-cols-[minmax(0,1fr)_340px]">
            <div className="flex flex-col gap-5">
              <section className="rounded-2xl border border-line p-6">
                <div className="flex flex-wrap items-center justify-between gap-3">
                  <h2 className="flex items-center gap-2 text-lg font-bold tracking-[-0.02em]">
                    <Icon name="sparkles" className="size-[18px] text-brand" />
                    How you fit this job
                  </h2>
                  {resumes && resumes.length > 1 && (
                    <label className="flex items-center gap-2 text-[13px] text-muted">
                      Resume
                      <select
                        value={resumeId}
                        onChange={(e) => {
                          setFit(null)
                          setFitError(null)
                          setResumeId(e.target.value)
                        }}
                        className="h-8 max-w-52 cursor-pointer truncate rounded-full border border-slate-300 px-3 text-[13px] font-medium text-ink"
                      >
                        {resumes.map((r) => (
                          <option key={r.id} value={r.id}>
                            {r.fileName}
                          </option>
                        ))}
                      </select>
                    </label>
                  )}
                </div>

                {!resumeId && resumes && (
                  <p className="mt-4 text-sm text-muted">
                    <a href="#/resumes" className="font-semibold text-brand">
                      Upload a resume
                    </a>{' '}
                    to see how you fit.
                  </p>
                )}
                {fitError && (
                  <div className="mt-4">
                    <Alert>{fitError}</Alert>
                  </div>
                )}
                {resumeId && !fit && !fitError && (
                  <div className="mt-5 flex flex-col gap-3" role="status">
                    <p className="flex items-center gap-2 text-sm text-muted">
                      <Spinner className="size-4" />
                      Comparing your resume with the job…
                    </p>
                    <Skeleton className="h-4" />
                    <Skeleton className="h-4 w-4/5" />
                    <Skeleton className="h-4 w-3/5" />
                  </div>
                )}
                {fit && (
                  <div className="mt-4 flex flex-col gap-6">
                    <p className="text-[15px] leading-relaxed text-subtle">{fit.summary}</p>
                    <div className="grid gap-6 sm:grid-cols-2">
                      <div>
                        <h3 className="mb-3 text-[13px] font-bold">Where you’re strong</h3>
                        <List items={fit.strengths} kind="good" />
                      </div>
                      <div>
                        <h3 className="mb-3 text-[13px] font-bold">Gaps to prepare for</h3>
                        <List items={fit.gaps} kind="gap" />
                      </div>
                    </div>
                    <dl className="grid gap-x-6 gap-y-2 rounded-xl bg-canvas p-4 text-sm sm:grid-cols-[140px_minmax(0,1fr)]">
                      <dt className="text-muted">Experience asked</dt>
                      <dd className="font-medium">{fit.experience.asked}</dd>
                      <dt className="text-muted">Your experience</dt>
                      <dd className="font-medium">{fit.experience.yours}</dd>
                      <dt className="text-muted">Verdict</dt>
                      <dd className="font-medium">{fit.experience.verdict}</dd>
                    </dl>
                    <div>
                      <h3 className="mb-3 text-[13px] font-bold">Tailor your resume for this job</h3>
                      <List items={fit.resumeTips} kind="tip" />
                    </div>
                  </div>
                )}
              </section>

              <section className="rounded-2xl border border-line p-6">
                <h2 className="text-lg font-bold tracking-[-0.02em]">Job description</h2>
                <div className={`relative mt-4 ${expanded ? '' : 'max-h-80 overflow-hidden'}`}>
                  <p className="text-[15px] leading-relaxed break-words whitespace-pre-wrap text-subtle">{job.descriptionText}</p>
                  {!expanded && <div className="pointer-events-none absolute inset-x-0 bottom-0 h-24 bg-gradient-to-t from-white" />}
                </div>
                <button type="button" onClick={() => setExpanded((x) => !x)} className={`${btn.ghost} mt-3 -ml-3`}>
                  {expanded ? 'Show less' : 'Show the full description'}
                </button>
              </section>
            </div>

            <aside className="flex flex-col gap-5 self-start lg:sticky lg:top-6">
              <section className="rounded-2xl border border-line p-6">
                <div className="flex items-center gap-4">
                  <FitRing score={job.fitScore} size={84} />
                  <div className="min-w-0">
                    <p className="text-[15px] font-bold">Fit score</p>
                    <p className="mt-0.5 text-[13px] leading-snug text-muted">From skills, experience, title and sponsorship</p>
                  </div>
                </div>
                {job.reasons.length > 0 && (
                  <ul className="mt-5 flex flex-col gap-2 border-t border-line-soft pt-4 text-[13px] text-subtle">
                    {job.reasons.map((r) => (
                      <li key={r} className="flex gap-2">
                        <span className="mt-[7px] size-1 shrink-0 rounded-full bg-slate-400" />
                        {r}
                      </li>
                    ))}
                  </ul>
                )}
              </section>

              <section className="rounded-2xl border border-line p-6">
                <h2 className="mb-3 text-[15px] font-bold">Skills</h2>
                <p className="mb-2 text-[13px] text-muted">You have</p>
                <div className="flex flex-wrap gap-1.5">
                  {job.matchedSkills.length ? (
                    job.matchedSkills.map((s) => (
                      <span key={s} className="rounded-full border border-good-line bg-good-bg px-2.5 py-0.5 text-xs font-medium text-good">
                        {s}
                      </span>
                    ))
                  ) : (
                    <span className="text-[13px] text-muted">None of the listed skills</span>
                  )}
                </div>
                <p className="mt-4 mb-2 text-[13px] text-muted">Missing from your resume</p>
                <div className="flex flex-wrap gap-1.5">
                  {job.missingSkills.length ? (
                    job.missingSkills.map((s) => (
                      <span key={s} className="rounded-full border border-dashed border-okay-line px-2.5 py-0.5 text-xs font-medium text-okay">
                        {s}
                      </span>
                    ))
                  ) : (
                    <span className="text-[13px] text-muted">Nothing. You cover every listed skill.</span>
                  )}
                </div>
              </section>

              <section className="rounded-2xl border border-line p-6">
                <h2 className="mb-4 text-[15px] font-bold">Details</h2>
                <dl className="flex flex-col gap-3 text-sm">
                  <div className="flex items-center justify-between gap-3">
                    <dt className="text-muted">Visa</dt>
                    <dd>
                      <SponsorshipBadge value={job.sponsorship} />
                    </dd>
                  </div>
                  <div className="flex justify-between gap-3">
                    <dt className="text-muted">Experience</dt>
                    <dd className="font-medium">{job.minYears === null ? 'Not stated' : job.minYears === 0 ? 'None required' : `${job.minYears}+ years`}</dd>
                  </div>
                  <div className="flex justify-between gap-3">
                    <dt className="text-muted">Salary</dt>
                    <dd className="font-medium">{job.salary ?? 'Not listed'}</dd>
                  </div>
                </dl>
              </section>
            </aside>
          </div>
        </>
      )}
    </>
  )
}
