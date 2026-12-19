import { useEffect, useState, type ChangeEvent, type DragEvent } from 'react'
import { HttpError, messageOf, request } from './api.ts'
import { findProblem, uploadFile, type Resume, type ResumeDetail } from './upload.ts'
import { PageHeader } from './Layout.tsx'

const dateFormat = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric', year: 'numeric' })
import { Alert, EmptyState, Icon, Skeleton, Spinner } from './ui.tsx'
import { btn } from './styles.ts'

/** Drag-and-drop upload zone, shared with the new-interview page. */
export function UploadZone({ onUploaded, onError }: { onUploaded: (r: Resume) => void; onError: (e: unknown) => void }) {
  const [progress, setProgress] = useState<number | null>(null)
  const [dragging, setDragging] = useState(false)
  const [problem, setProblem] = useState<string | null>(null)
  const uploading = progress !== null

  async function upload(files: File[]) {
    if (uploading || files.length === 0) return
    const p = findProblem(files)
    setProblem(p)
    if (p) return
    setProgress(0)
    try {
      onUploaded(await uploadFile(files[0], setProgress))
    } catch (e) {
      onError(e)
    } finally {
      setProgress(null)
    }
  }

  function onPick(e: ChangeEvent<HTMLInputElement>) {
    const files = [...(e.target.files ?? [])]
    e.target.value = '' // so that picking the same file again triggers another change event
    upload(files)
  }

  function onDrop(e: DragEvent) {
    e.preventDefault()
    setDragging(false)
    upload([...e.dataTransfer.files])
  }

  return (
    <div className="flex flex-col gap-3">
      <label
        onDragOver={(e) => {
          e.preventDefault()
          setDragging(true)
        }}
        onDragLeave={() => setDragging(false)}
        onDrop={onDrop}
        className={`flex flex-col items-center gap-3 rounded-2xl border-2 border-dashed px-6 py-10 text-center transition-colors focus-within:border-brand ${
          dragging ? 'border-brand bg-brand-soft' : 'border-line bg-canvas'
        } ${uploading ? '' : 'cursor-pointer hover:border-brand-line hover:bg-brand-soft/50'}`}
      >
        <input type="file" accept=".pdf,.docx" onChange={onPick} disabled={uploading} className="sr-only" />
        <span className="flex size-12 items-center justify-center rounded-xl bg-white text-brand shadow-sm ring-1 ring-line">
          {uploading ? <Spinner /> : <Icon name="upload" className="size-5" />}
        </span>
        {!uploading ? (
          <>
            <span className="text-[15px] font-semibold">
              Drop your resume here, or <span className="text-brand">choose a file</span>
            </span>
            <span className="text-[13px] text-muted">PDF or DOCX, up to 5 MB</span>
          </>
        ) : (
          <>
            <span className="text-[15px] font-semibold">
              {progress < 100 ? `Uploading… ${progress}%` : 'Reading your resume…'}
            </span>
            <span className="h-1.5 w-56 overflow-hidden rounded-full bg-line">
              <span className="block h-full bg-brand transition-[width]" style={{ width: `${progress}%` }} />
            </span>
          </>
        )}
      </label>
      {problem && <Alert>{problem}</Alert>}
    </div>
  )
}

export default function ResumesPage({ onSessionExpired }: { onSessionExpired: () => void }) {
  const [resumes, setResumes] = useState<Resume[] | null>(null)
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [preview, setPreview] = useState<ResumeDetail | null>(null)
  const [error, setError] = useState<string | null>(null)

  function handleError(e: unknown) {
    if (e instanceof HttpError && e.status === 401) onSessionExpired()
    else setError(messageOf(e))
  }

  useEffect(() => {
    const controller = new AbortController()
    request('/api/resumes', { signal: controller.signal })
      .then(async (response) => setResumes(await response.json()))
      .catch((e) => {
        if (!controller.signal.aborted) handleError(e)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- load once
  }, [])

  useEffect(() => {
    if (!selectedId) return
    const controller = new AbortController()
    request(`/api/resumes/${selectedId}`, { signal: controller.signal })
      .then(async (response) => setPreview(await response.json()))
      .catch((e) => {
        if (controller.signal.aborted) return
        setSelectedId(null)
        handleError(e)
      })
    return () => controller.abort()
    // oxlint-disable-next-line react-hooks/exhaustive-deps -- only when the selection changes
  }, [selectedId])

  async function remove(resume: Resume) {
    if (!window.confirm(`Delete "${resume.fileName}"? This can't be undone.`)) return
    setError(null)
    try {
      await request(`/api/resumes/${resume.id}`, { method: 'DELETE' })
    } catch (e) {
      // 404: already deleted, e.g. in another tab
      if (!(e instanceof HttpError && e.status === 404)) return handleError(e)
    }
    setResumes((current) => current?.filter((r) => r.id !== resume.id) ?? null)
    setSelectedId((current) => (current === resume.id ? null : current))
  }

  const selected = resumes?.find((r) => r.id === selectedId)

  return (
    <>
      <PageHeader title="Resumes" subtitle="Upload your resume once, then use it for as many interviews as you like." />

      <div className="mt-10">
        <UploadZone
          onUploaded={(resume) => {
            setError(null)
            setResumes((current) => [resume, ...(current ?? [])])
            setSelectedId(resume.id)
          }}
          onError={handleError}
        />
      </div>

      {error && (
        <div className="mt-4">
          <Alert>{error}</Alert>
        </div>
      )}

      <section className="mt-12">
        <h2 className="mb-4 text-xl font-bold tracking-[-0.02em]">Your resumes</h2>

        {!resumes && !error && (
          <div className="grid gap-3 sm:grid-cols-2">
            {[0, 1].map((i) => (
              <Skeleton key={i} className="h-[76px]" />
            ))}
          </div>
        )}
        {resumes?.length === 0 && <EmptyState icon="file" title="You haven’t uploaded a resume yet." />}

        {resumes && resumes.length > 0 && (
          <div className="flex flex-col gap-6 lg:flex-row lg:items-start">
            <ul className={`grid grid-cols-[minmax(0,1fr)] gap-3 ${selected ? 'lg:w-[440px] lg:shrink-0' : 'w-full sm:grid-cols-2'}`}>
              {resumes.map((resume) => {
                const active = resume.id === selectedId
                return (
                  <li
                    key={resume.id}
                    className={`flex items-center gap-3 rounded-xl border px-4 py-3.5 transition-colors ${
                      active ? 'border-brand bg-brand-soft/60' : 'border-line hover:border-slate-300'
                    }`}
                  >
                    <span className="flex size-10 shrink-0 items-center justify-center rounded-lg bg-brand-soft text-brand">
                      <Icon name="file" className="size-5" />
                    </span>
                    <button
                      type="button"
                      aria-pressed={active}
                      onClick={() => setSelectedId(active ? null : resume.id)}
                      className="min-w-0 flex-1 cursor-pointer text-left"
                    >
                      <span className="block truncate text-[15px] font-semibold">{resume.fileName}</span>
                      <span className="text-[13px] text-muted">Uploaded {dateFormat.format(new Date(resume.uploadedAt))}</span>
                    </button>
                    <a href={`#/new/${resume.id}`} className={btn.small}>
                      Interview
                    </a>
                    <button type="button" aria-label={`Delete ${resume.fileName}`} onClick={() => remove(resume)} className={btn.danger}>
                      <Icon name="trash" className="size-4" />
                    </button>
                  </li>
                )
              })}
            </ul>

            {selected && (
              <aside aria-label="Resume preview" className="min-w-0 flex-1 rounded-2xl border border-line">
                <div className="flex items-center justify-between gap-3 border-b border-line px-5 py-3.5">
                  <p className="truncate text-sm font-semibold">{selected.fileName}</p>
                  <button type="button" aria-label="Close preview" onClick={() => setSelectedId(null)} className={btn.ghost}>
                    <Icon name="x" className="size-4" />
                  </button>
                </div>
                <div className="max-h-[560px] overflow-auto px-5 py-4">
                  {preview?.id === selected.id ? (
                    <pre className="font-sans text-sm leading-relaxed break-words whitespace-pre-wrap text-subtle">
                      {preview.extractedText}
                    </pre>
                  ) : (
                    <div className="flex flex-col gap-2">
                      {[0, 1, 2, 3, 4].map((i) => (
                        <Skeleton key={i} className="h-4" />
                      ))}
                    </div>
                  )}
                </div>
              </aside>
            )}
          </div>
        )}
      </section>
    </>
  )
}
