import { useEffect, useState, type ChangeEvent, type DragEvent } from 'react'

type Resume = { id: string; fileName: string; uploadedAt: string }
type ResumeDetail = Resume & { extractedText: string }

const maxFileSize = 5 * 1024 * 1024

class HttpError extends Error {
  status: number

  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

function toError(status: number, body: string): HttpError {
  try {
    const { detail } = JSON.parse(body)
    if (typeof detail === 'string') return new HttpError(status, detail)
  } catch {
    // Not one of the API's own error messages
  }
  return new HttpError(status, `Something went wrong (HTTP ${status})`)
}

async function request(url: string, init?: RequestInit): Promise<Response> {
  const response = await fetch(url, init)
  if (!response.ok) throw toError(response.status, await response.text())
  return response
}

// fetch can't report upload progress, XMLHttpRequest can.
function uploadFile(file: File, onProgress: (percent: number) => void): Promise<Resume> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest()
    xhr.open('POST', '/api/resumes')
    xhr.upload.onprogress = (e) => {
      if (e.lengthComputable) onProgress(Math.round((e.loaded / e.total) * 100))
    }
    xhr.onload = () => {
      if (xhr.status === 201) resolve(JSON.parse(xhr.responseText))
      else reject(toError(xhr.status, xhr.responseText))
    }
    xhr.onerror = () => reject(new Error('Could not reach the server'))
    const form = new FormData()
    form.append('file', file)
    xhr.send(form)
  })
}

// Catches obvious mistakes before uploading. The API checks everything again.
function findProblem(files: File[]): string | null {
  if (files.length !== 1) return 'Upload one file at a time.'
  if (!/\.(pdf|docx)$/i.test(files[0].name)) return 'Only PDF and DOCX files are accepted.'
  if (files[0].size === 0) return 'The file is empty. Choose a PDF or DOCX file.'
  if (files[0].size > maxFileSize) return 'The file is larger than 5 MB.'
  return null
}

export default function MyResumes({ onSessionExpired }: { onSessionExpired: () => void }) {
  const [resumes, setResumes] = useState<Resume[] | null>(null)
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [preview, setPreview] = useState<ResumeDetail | null>(null)
  const [progress, setProgress] = useState<number | null>(null) // null when not uploading
  const [dragging, setDragging] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const uploading = progress !== null

  function handleError(e: unknown) {
    if (e instanceof HttpError && e.status === 401) onSessionExpired()
    else setError(e instanceof HttpError ? e.message : 'Could not reach the server')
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

  async function upload(files: File[]) {
    if (uploading || files.length === 0) return
    const problem = findProblem(files)
    setError(problem)
    if (problem) return

    setProgress(0)
    try {
      const resume = await uploadFile(files[0], setProgress)
      setResumes((current) => [resume, ...(current ?? [])])
      setSelectedId(resume.id)
    } catch (e) {
      handleError(e)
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

  return (
    <section className="flex w-full max-w-2xl flex-col gap-4">
      <h2 className="text-xl font-semibold">My Resumes</h2>

      <label
        onDragOver={(e) => {
          e.preventDefault()
          setDragging(true)
        }}
        onDragLeave={() => setDragging(false)}
        onDrop={onDrop}
        className={`rounded-lg border-2 border-dashed p-8 text-center focus-within:border-blue-500 ${
          dragging ? 'border-blue-500 bg-blue-50' : 'border-slate-300 bg-white'
        } ${uploading ? '' : 'cursor-pointer hover:border-slate-400'}`}
      >
        <input type="file" accept=".pdf,.docx" onChange={onPick} disabled={uploading} className="sr-only" />
        {!uploading && (
          <>
            <span className="font-medium">Drop your resume here, or click to choose a file</span>
            <span className="block text-sm text-slate-500">PDF or DOCX, up to 5 MB</span>
          </>
        )}
        {uploading && (
          <>
            <span>{progress < 100 ? `Uploading… ${progress}%` : 'Extracting text…'}</span>
            <progress value={progress} max={100} aria-label="Upload progress" className="mt-2 block w-full" />
          </>
        )}
      </label>

      {error && (
        <p role="alert" className="rounded-md border border-red-200 bg-red-50 p-3 text-red-700">
          {error}
        </p>
      )}

      {resumes === null && !error && <p className="text-slate-500">Loading…</p>}
      {resumes?.length === 0 && <p className="text-slate-500">You haven't uploaded a resume yet.</p>}
      {resumes && resumes.length > 0 && (
        <ul className="divide-y divide-slate-200 rounded-lg border border-slate-200 bg-white">
          {resumes.map((resume) => (
            <li key={resume.id} className="p-3">
              <div className="flex items-center gap-3">
                <button
                  type="button"
                  aria-expanded={selectedId === resume.id}
                  onClick={() => setSelectedId(selectedId === resume.id ? null : resume.id)}
                  className="min-w-0 flex-1 cursor-pointer text-left"
                >
                  <span className="block truncate font-medium">{resume.fileName}</span>
                  <span className="text-sm text-slate-500">{new Date(resume.uploadedAt).toLocaleString()}</span>
                </button>
                <button
                  type="button"
                  aria-label={`Delete ${resume.fileName}`}
                  onClick={() => remove(resume)}
                  className="cursor-pointer rounded-md px-3 py-1 text-red-700 hover:bg-red-50"
                >
                  Delete
                </button>
              </div>
              {selectedId === resume.id && (
                <pre className="mt-3 max-h-96 overflow-auto rounded-md bg-slate-50 p-3 font-sans text-sm break-words whitespace-pre-wrap">
                  {preview?.id === resume.id ? preview.extractedText : 'Loading…'}
                </pre>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
