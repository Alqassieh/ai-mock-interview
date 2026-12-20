import { useEffect, useState, type FormEvent } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import { loadSearch, saveSearch, timeAgo, type JobDetail, type JobMatch, type JobSearch, type MatchesResponse } from './jobs.ts'
import { PageHeader } from './Layout.tsx'
import { btn, field, fitTone, sponsorshipLabels } from './styles.ts'
import { Alert, CompanyMark, EmptyState, Icon, Ring, Skeleton, Spinner } from './ui.tsx'
import type { Resume } from './upload.ts'

const windows = [
  { hours: 24, label: 'Last 24 hours' },
  { hours: 72, label: 'Last 3 days' },
  { hours: 168, label: 'Last 7 days' },
]
const levels = [
  { value: 'any', label: 'Any level' },
  { value: 'intern', label: 'Internship' },
  { value: 'junior', label: 'Entry / junior' },
  { value: 'mid', label: 'Mid level' },
] as const

const select =
  'h-10 cursor-pointer rounded-full border border-slate-300 bg-white pr-8 pl-4 text-sm font-medium text-ink focus:border-brand focus:ring-3 focus:ring-brand/15 focus:outline-none'

export function SponsorshipBadge({ value }: { value: JobMatch['sponsorship'] }) {
  const s = sponsorshipLabels[value]
  return (
    <span className={`inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-xs font-semibold ${s.className}`}>
      <Icon name={value === 'ok' ? 'check' : value === 'blocked' ? 'x' : 'alert'} className="size-3" />
      {s.label}
    </span>
  )
}

export function FitRing({ score, size = 56 }: { score: number; size?: number }) {
  return (
    <Ring value={score} max={100} size={size} stroke={size > 60 ? 8 : 5} color={fitTone(score).stroke} label={`Fit score ${score} out of 100`}>
      <span className={`font-bold tabular-nums ${size > 60 ? 'text-2xl' : 'text-sm'}`}>{score}</span>
      {size > 60 && <span className="text-[11px] text-muted">fit</span>}
    </Ring>
  )
}

function JobCard({ job, resumeId }: { job: JobMatch; resumeId: string }) {
  const skills = [
    ...job.matchedSkills.map((s) => ({ s, have: true })),
    ...job.missingSkills.map((s) => ({ s, have: false })),
  ].slice(0, 7)
  return (
    <li>
      <a
        href={`#/jobs/${job.id}?resume=${resumeId}`}
        className="flex gap-4 rounded-2xl border border-line p-5 transition-colors hover:border-slate-300 hover:bg-canvas/60 sm:gap-5"
      >
        <CompanyMark name={job.company} />
        <div className="min-w-0 flex-1">
          <div className="flex items-center justify-between gap-3">
            <p className="text-[13px] font-semibold text-subtle">{job.company}</p>
            <span className={`rounded-full px-2.5 py-0.5 text-xs font-bold sm:hidden ${fitTone(job.fitScore).bg} ${fitTone(job.fitScore).text}`}>
              {job.fitScore} fit
            </span>
          </div>
          <h3 className="mt-0.5 text-[17px] leading-snug font-bold tracking-[-0.01em]">{job.title}</h3>
          <p className="mt-1.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-[13px] text-muted">
            <span className="inline-flex items-center gap-1">
              <Icon name="mapPin" className="size-3.5" />
              {job.isRemote ? `Remote · ${job.location}` : job.location}
            </span>
            <span>Posted {timeAgo(job.postedAt)}</span>
            {job.minYears !== null && <span>{job.minYears === 0 ? 'No experience required' : `${job.minYears}+ years`}</span>}
            {job.salary && <span>{job.salary}</span>}
          </p>
          <div className="mt-3 flex flex-wrap items-center gap-1.5">
            <SponsorshipBadge value={job.sponsorship} />
            {skills.map(({ s, have }) => (
              <span
                key={s}
                className={`rounded-full border px-2.5 py-0.5 text-xs font-medium ${
                  have ? 'border-good-line bg-good-bg text-good' : 'border-dashed border-okay-line text-okay'
                }`}
              >
                {have ? '' : '+ '}
                {s}
              </span>
            ))}
          </div>
          {job.reasons.length > 0 && <p className="mt-3 text-[13px] text-subtle">{job.reasons.join(' · ')}</p>}
        </div>
        <div className="hidden flex-col items-center gap-1 sm:flex">
          <FitRing score={job.fitScore} />
          <span className="text-[11px] font-medium text-muted">Fit</span>
        </div>
      </a>
    </li>
  )
}

export default function FindJobsPage({ onSessionExpired }: { onSessionExpired: () => void }) {
  const saved = loadSearch()
  const [resumes, setResumes] = useState<Resume[] | null>(null)
  const [search, setSearch] = useState<JobSearch>({
    resumeId: saved.resumeId ?? '',
    title: saved.title ?? '',
    postedWithinHours: saved.postedWithinHours ?? 72,
    level: saved.level ?? 'any',
    needsSponsorship: saved.needsSponsorship ?? false,
  })
  const [active, setActive] = useState<JobSearch | null>(saved.resumeId && saved.title ? (search as JobSearch) : null)
  const [results, setResults] = useState<MatchesResponse | null>(null)
  const [page, setPage] = useState(1)
  const [loading, setLoading] = useState(Boolean(saved.resumeId && saved.title))
  const [error, setError] = useState<string | null>(null)

  const [showImport, setShowImport] = useState(false)
  const [importUrl, setImportUrl] = useState('')
  const [importing, setImporting] = useState(false)
  const [importError, setImportError] = useState<string | null>(null)

  function handleError(e: unknown, set = setError) {
    if (e instanceof HttpError && e.status === 401) onSessionExpired()
    else if (e instanceof HttpError && e.status === 404) set('Job matching isn’t available on the server yet.')
    else set(messageOf(e))
  }

  useEffect(() => {
    const controller = new AbortController()
    request('/api/resumes', { signal: controller.signal })
      .then(async (r) => {
        const list: Resume[] = await r.json()
        setResumes(list)
        setSearch((s) => (s.resumeId && list.some((x) => x.id === s.resumeId) ? s : { ...s, resumeId: list[0]?.id ?? '' }))
      })
      .catch((e) => {
        if (!controller.signal.aborted) handleError(e)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- load once
  }, [])

  // Runs the active search; filters re-run it right away.
  useEffect(() => {
    if (!active) return
    const controller = new AbortController()
    const q = new URLSearchParams({
      resumeId: active.resumeId,
      title: active.title,
      postedWithinHours: String(active.postedWithinHours),
      level: active.level,
      needsSponsorship: String(active.needsSponsorship),
      page: String(page),
    })
    request(`/api/jobs/matches?${q}`, { signal: controller.signal })
      .then(async (r) => {
        const data: MatchesResponse = await r.json()
        setResults((prev) => (page > 1 && prev ? { ...data, items: [...prev.items, ...data.items] } : data))
      })
      .catch((e) => {
        if (!controller.signal.aborted) handleError(e)
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- re-run when the search or page changes
  }, [active, page])

  function run(next: JobSearch) {
    setSearch(next)
    saveSearch(next)
    setPage(1)
    setError(null)
    setLoading(Boolean(next.resumeId && next.title.trim()))
    setActive(next.resumeId && next.title.trim() ? { ...next, title: next.title.trim() } : null)
  }

  function onSubmit(e: FormEvent) {
    e.preventDefault()
    run(search)
  }

  function setFilter(patch: Partial<JobSearch>) {
    const next = { ...search, ...patch }
    if (active) run(next)
    else setSearch(next)
  }

  async function importJob(e: FormEvent) {
    e.preventDefault()
    setImporting(true)
    setImportError(null)
    try {
      const r = await request('/api/jobs/import', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ url: importUrl.trim() }),
      })
      const job: JobDetail = await r.json()
      window.location.hash = `#/jobs/${job.id}${search.resumeId ? `?resume=${search.resumeId}` : ''}`
    } catch (err) {
      handleError(err, setImportError)
      setImporting(false)
    }
  }

  const noResumes = resumes?.length === 0

  return (
    <>
      <PageHeader
        title="Find jobs"
        subtitle="Fresh US job postings, ranked by how well they fit your resume."
        action={
          <button type="button" onClick={() => setShowImport((s) => !s)} aria-expanded={showImport} className={btn.secondary}>
            <Icon name="link" className="size-4" />
            Paste a job link
          </button>
        }
      />

      {showImport && (
        <form onSubmit={importJob} className="mt-8 rounded-2xl border border-line bg-canvas p-5">
          <label htmlFor="import-url" className="text-sm font-semibold">
            Job posting link
          </label>
          <p className="mt-1 text-[13px] text-muted">Greenhouse, Lever and Ashby links work. For anything else, paste the description when you start an interview.</p>
          <div className="mt-3 flex flex-wrap gap-3">
            <input
              id="import-url"
              required
              type="url"
              placeholder="https://boards.greenhouse.io/company/jobs/123456"
              value={importUrl}
              onChange={(e) => setImportUrl(e.target.value)}
              className={`${field} min-w-0 flex-1 basis-80`}
            />
            <button type="submit" disabled={importing} className={btn.primary}>
              {importing && <Spinner className="size-4 border-white/40 border-t-white" />}
              Open job
            </button>
          </div>
          {importError && (
            <div className="mt-3">
              <Alert>{importError}</Alert>
            </div>
          )}
        </form>
      )}

      {noResumes ? (
        <div className="mt-10">
          <EmptyState
            icon="file"
            title="Upload a resume first. Jobs are matched against it."
            action={
              <a href="#/resumes" className={btn.primary}>
                Upload a resume
              </a>
            }
          />
        </div>
      ) : (
        <>
          <form onSubmit={onSubmit} className="mt-10 flex flex-col gap-4 rounded-2xl border border-line p-4 sm:p-5">
            <div className="flex flex-wrap gap-3">
              <label className="relative min-w-0 flex-[2_1_280px]">
                <span className="sr-only">Job title</span>
                <Icon name="search" className="pointer-events-none absolute top-1/2 left-4 size-[18px] -translate-y-1/2 text-muted" />
                <input
                  required
                  maxLength={100}
                  placeholder="Job title, e.g. Software Engineer"
                  value={search.title}
                  onChange={(e) => setSearch({ ...search, title: e.target.value })}
                  className={`${field} h-12 rounded-full pl-11`}
                />
              </label>
              <label className="min-w-0 flex-[1_1_200px]">
                <span className="sr-only">Resume</span>
                <select
                  required
                  value={search.resumeId}
                  onChange={(e) => setSearch({ ...search, resumeId: e.target.value })}
                  className={`${select} h-12 w-full truncate`}
                  disabled={!resumes}
                >
                  {!resumes && <option>Loading resumes…</option>}
                  {resumes?.map((r) => (
                    <option key={r.id} value={r.id}>
                      {r.fileName}
                    </option>
                  ))}
                </select>
              </label>
              <button type="submit" disabled={!resumes} className={`${btn.primary} h-12`}>
                Find matches
              </button>
            </div>
            <div className="flex flex-wrap items-center gap-3 border-t border-line-soft pt-4">
              <select
                aria-label="Posted within"
                value={search.postedWithinHours}
                onChange={(e) => setFilter({ postedWithinHours: Number(e.target.value) })}
                className={select}
              >
                {windows.map((w) => (
                  <option key={w.hours} value={w.hours}>
                    {w.label}
                  </option>
                ))}
              </select>
              <select
                aria-label="Level"
                value={search.level}
                onChange={(e) => setFilter({ level: e.target.value as JobSearch['level'] })}
                className={select}
              >
                {levels.map((l) => (
                  <option key={l.value} value={l.value}>
                    {l.label}
                  </option>
                ))}
              </select>
              <label className="flex cursor-pointer items-center gap-2.5 rounded-full border border-slate-300 px-4 py-2 text-sm font-medium has-checked:border-brand has-checked:bg-brand-soft has-checked:text-brand">
                <input
                  type="checkbox"
                  checked={search.needsSponsorship}
                  onChange={(e) => setFilter({ needsSponsorship: e.target.checked })}
                  className="size-4 accent-brand"
                />
                I need visa sponsorship
              </label>
            </div>
          </form>

          {error && (
            <div className="mt-6">
              <Alert onRetry={() => active && run(active)}>{error}</Alert>
            </div>
          )}

          {!active && !error && (
            <div className="mt-10">
              <EmptyState icon="search" title="Type the role you’re going for to see matching jobs." />
            </div>
          )}

          {active && loading && page === 1 && (
            <ul className="mt-8 flex flex-col gap-3">
              {[0, 1, 2, 3].map((i) => (
                <Skeleton key={i} className="h-36 rounded-2xl" />
              ))}
            </ul>
          )}

          {active && results && !(loading && page === 1) && (
            <section className="mt-8">
              <div className="mb-4 flex flex-wrap items-baseline justify-between gap-2">
                <h2 className="text-xl font-bold tracking-[-0.02em]">
                  {results.total} {results.total === 1 ? 'match' : 'matches'}
                  <span className="font-normal text-muted"> for “{active.title}”</span>
                </h2>
                {results.lastScanAt && <p className="text-[13px] text-muted">Jobs updated {timeAgo(results.lastScanAt)}</p>}
              </div>

              {results.items.length === 0 ? (
                <EmptyState
                  icon="briefcase"
                  title={
                    results.lastScanAt
                      ? 'No matches with these filters. Try a wider time window or a broader title.'
                      : 'The job list is still being built. Check back after the first daily scan.'
                  }
                />
              ) : (
                <>
                  <ul className="flex flex-col gap-3">
                    {results.items.map((job) => (
                      <JobCard key={job.id} job={job} resumeId={active.resumeId} />
                    ))}
                  </ul>
                  {results.items.length < results.total && (
                    <div className="mt-6 flex justify-center">
                      <button type="button" onClick={() => {
                          setLoading(true)
                          setPage((p) => p + 1)
                        }} disabled={loading} className={btn.secondary}>
                        {loading && <Spinner className="size-4" />}
                        Show more jobs
                      </button>
                    </div>
                  )}
                </>
              )}
            </section>
          )}
        </>
      )}
    </>
  )
}
