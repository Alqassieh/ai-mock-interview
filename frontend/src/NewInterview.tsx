import { useEffect, useState, type FormEvent } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import { AnalyzingScreen, PageHeader } from './Layout.tsx'
import { UploadZone } from './ResumesPage.tsx'
import type { Resume } from './upload.ts'
import { Alert, Icon, Skeleton } from './ui.tsx'
import { btn } from './styles.ts'


function Step({ n, title, done, children }: { n: number; title: string; done: boolean; children: React.ReactNode }) {
  return (
    <section className="grid grid-cols-[32px_minmax(0,1fr)] gap-x-4 gap-y-4">
      <span
        className={`flex size-8 items-center justify-center rounded-full text-sm font-bold ${
          done ? 'bg-brand text-white' : 'bg-brand-soft text-brand'
        }`}
      >
        {done ? <Icon name="check" className="size-4" /> : n}
      </span>
      <h2 className="self-center text-lg font-bold tracking-[-0.02em]">{title}</h2>
      <div className="col-start-2">{children}</div>
    </section>
  )
}

export default function NewInterview({
  initialResumeId,
  onSessionExpired,
}: {
  initialResumeId?: string
  onSessionExpired: () => void
}) {
  const [resumes, setResumes] = useState<Resume[] | null>(null)
  const [resumeId, setResumeId] = useState<string | undefined>(initialResumeId)
  const [jobTitle, setJobTitle] = useState('')
  const [withDescription, setWithDescription] = useState(false)
  const [jobDescription, setJobDescription] = useState('')
  const [analyzing, setAnalyzing] = useState(false)
  const [error, setError] = useState<string | null>(null)

  function handleError(e: unknown) {
    if (e instanceof HttpError && e.status === 401) onSessionExpired()
    else setError(messageOf(e))
  }

  useEffect(() => {
    const controller = new AbortController()
    request('/api/resumes', { signal: controller.signal })
      .then(async (response) => {
        const list: Resume[] = await response.json()
        setResumes(list)
        setResumeId((current) => (current && list.some((r) => r.id === current) ? current : list[0]?.id))
      })
      .catch((e) => {
        if (!controller.signal.aborted) handleError(e)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- load once
  }, [])


  async function start(e: FormEvent) {
    e.preventDefault()
    if (!resumeId) return
    setAnalyzing(true)
    setError(null)
    try {
      const response = await request('/api/interviews', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          resumeId,
          jobTitle: jobTitle.trim(),
          ...(withDescription && jobDescription.trim() ? { jobDescription: jobDescription.trim() } : {}),
        }),
      })
      const { id } = await response.json()
      window.location.hash = `#/interviews/${id}`
    } catch (err) {
      handleError(err)
      setAnalyzing(false)
    }
  }

  if (analyzing) {
    return <AnalyzingScreen forWhat={<span className="font-semibold text-ink">{jobTitle.trim()}</span>} />
  }

  return (
    <>
      <PageHeader title="New interview" subtitle="Pick a resume and the role you’re preparing for. Your AI interviewer tailors the questions to both." />

      <form onSubmit={start} className="mt-12 flex max-w-[720px] flex-col gap-10">
        <Step n={1} title="Choose a resume" done={Boolean(resumeId)}>
          {!resumes && !error && <Skeleton className="h-16" />}
          {resumes && resumes.length === 0 && (
            <UploadZone
              onUploaded={(r) => {
                setResumes([r])
                setResumeId(r.id)
              }}
              onError={handleError}
            />
          )}
          {resumes && resumes.length > 0 && (
            <fieldset className="flex min-w-0 flex-col gap-2.5">
              <legend className="sr-only">Resume</legend>
              {resumes.map((r) => (
                <label
                  key={r.id}
                  className={`flex cursor-pointer items-center gap-3 rounded-xl border px-4 py-3.5 transition-colors ${
                    r.id === resumeId ? 'border-brand bg-brand-soft/60' : 'border-line hover:border-slate-300'
                  }`}
                >
                  <input
                    type="radio"
                    name="resume"
                    value={r.id}
                    checked={r.id === resumeId}
                    onChange={() => setResumeId(r.id)}
                    className="size-4 accent-brand"
                  />
                  <Icon name="file" className="size-5 text-brand" />
                  <span className="min-w-0 flex-1 truncate text-[15px] font-semibold">{r.fileName}</span>
                </label>
              ))}
              <a href="#/resumes" className="mt-1 self-start text-sm font-medium text-brand hover:text-brand-hover">
                Upload a different resume
              </a>
            </fieldset>
          )}
        </Step>

        <Step n={2} title="Which role are you interviewing for?" done={jobTitle.trim().length > 0}>
          <input
            required
            maxLength={100}
            value={jobTitle}
            onChange={(e) => setJobTitle(e.target.value)}
            placeholder="e.g. Junior Backend Developer"
            aria-label="Job title"
            className="h-12 w-full rounded-xl border border-slate-300 px-4 text-[15px] placeholder:text-slate-400 focus:border-brand focus:ring-3 focus:ring-brand/15 focus:outline-none"
          />
          <label className="mt-4 flex cursor-pointer items-center gap-2.5 text-sm text-subtle">
            <input
              type="checkbox"
              checked={withDescription}
              onChange={(e) => setWithDescription(e.target.checked)}
              className="size-4 accent-brand"
            />
            I have the job description. Use it to make the questions more specific.
          </label>
          {withDescription && (
            <div className="mt-3 flex flex-col gap-1.5">
              <textarea
                aria-label="Job description"
                rows={8}
                maxLength={15000}
                value={jobDescription}
                onChange={(e) => setJobDescription(e.target.value)}
                placeholder="Paste the full job posting here: responsibilities, requirements, nice-to-haves…"
                className="w-full resize-y rounded-xl border border-slate-300 px-4 py-3 text-[15px] leading-relaxed placeholder:text-slate-400 focus:border-brand focus:ring-3 focus:ring-brand/15 focus:outline-none"
              />
              <p className="text-right text-xs text-muted tabular-nums">{jobDescription.length.toLocaleString()} / 15,000</p>
            </div>
          )}
          <p className="mt-4 text-sm text-muted">
            Looking for a real opening?{' '}
            <a href="#/jobs" className="font-semibold text-brand hover:text-brand-hover">
              Find jobs that match your resume
            </a>
          </p>
        </Step>

        <Step n={3} title="Get your analysis" done={false}>
          <p className="mb-5 text-[15px] text-muted">
            The AI reads your resume, compares it with the role and plans your interview. You’ll see the analysis before it starts.
          </p>
          {error && (
            <div className="mb-5">
              <Alert>{error}</Alert>
            </div>
          )}
          <button type="submit" disabled={!resumeId || !jobTitle.trim()} className={btn.primary}>
            <Icon name="sparkles" className="size-4" />
            Analyze my resume
          </button>
        </Step>
      </form>
    </>
  )
}
