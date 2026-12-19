import { useState, type FormEvent } from 'react'
import { HttpError, messageOf, request } from './api.ts'

type Props = { resumeId: string; onSessionExpired: () => void }

export default function StartInterview({ resumeId, onSessionExpired }: Props) {
  const [open, setOpen] = useState(false)
  const [jobTitle, setJobTitle] = useState('')
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function start(e: FormEvent) {
    e.preventDefault()
    setLoading(true)
    setError(null)
    try {
      const response = await request('/api/interviews', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ resumeId, jobTitle }),
      })
      const { id } = await response.json()
      window.location.hash = `#/interviews/${id}`
    } catch (e) {
      if (e instanceof HttpError && e.status === 401) onSessionExpired()
      else setError(messageOf(e))
      setLoading(false)
    }
  }

  if (loading) {
    return (
      <p role="status" className="mt-3 flex items-center gap-3 rounded-md bg-blue-50 p-3 text-blue-900">
        <span className="size-5 animate-spin rounded-full border-2 border-blue-300 border-t-blue-700" />
        Analyzing your resume… This can take up to a minute.
      </p>
    )
  }

  if (!open) {
    return (
      <button
        type="button"
        onClick={() => setOpen(true)}
        className="mt-2 cursor-pointer rounded-md bg-blue-700 px-3 py-1.5 text-sm text-white hover:bg-blue-800"
      >
        Start mock interview
      </button>
    )
  }

  return (
    <form onSubmit={start} className="mt-3 flex flex-col gap-2">
      <label className="text-sm font-medium">
        Which job are you interviewing for?
        <input
          autoFocus
          required
          maxLength={100}
          value={jobTitle}
          onChange={(e) => setJobTitle(e.target.value)}
          placeholder="e.g. Junior Backend Developer"
          className="mt-1 block w-full rounded-md border border-slate-300 px-3 py-2 font-normal"
        />
      </label>
      {error && (
        <p role="alert" className="text-sm text-red-700">
          {error}
        </p>
      )}
      <div className="flex gap-2">
        <button
          type="submit"
          disabled={!jobTitle.trim()}
          className="cursor-pointer rounded-md bg-blue-700 px-3 py-1.5 text-sm text-white hover:bg-blue-800 disabled:cursor-default disabled:opacity-50"
        >
          Start
        </button>
        <button
          type="button"
          onClick={() => setOpen(false)}
          className="cursor-pointer rounded-md px-3 py-1.5 text-sm hover:bg-slate-100"
        >
          Cancel
        </button>
      </div>
    </form>
  )
}
