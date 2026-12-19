import { useEffect, useState } from 'react'

type Health = { status: string; db: string }

async function fetchHealth(signal: AbortSignal): Promise<Health> {
  const response = await fetch('/api/health', { signal })
  // The API answers 503 with a JSON body when the database is down;
  // anything that isn't JSON means the API itself wasn't reached.
  if (!response.headers.get('content-type')?.includes('application/json')) {
    throw new Error(`API unreachable (HTTP ${response.status})`)
  }
  return response.json()
}

export default function SystemHealth() {
  const [health, setHealth] = useState<Health | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    fetchHealth(controller.signal)
      .then(setHealth)
      .catch((e: Error) => {
        if (!controller.signal.aborted) setError(e.message)
      })
    return () => controller.abort()
  }, [])

  return (
    <section className="w-72 rounded-lg border border-slate-200 bg-white p-6">
      <h2 className="mb-3 font-medium">System health</h2>
      {error && <p className="text-red-700">{error}</p>}
      {!error && !health && <p className="text-slate-500">Checking…</p>}
      {health && (
        <dl className={health.status === 'ok' ? 'text-green-700' : 'text-red-700'}>
          <div className="flex justify-between">
            <dt className="text-slate-600">API</dt>
            <dd>{health.status}</dd>
          </div>
          <div className="flex justify-between">
            <dt className="text-slate-600">Database</dt>
            <dd>{health.db}</dd>
          </div>
        </dl>
      )}
    </section>
  )
}
