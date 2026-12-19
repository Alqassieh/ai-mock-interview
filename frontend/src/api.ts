export class HttpError extends Error {
  status: number

  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

export function toError(status: number, body: string): HttpError {
  try {
    const { detail } = JSON.parse(body)
    if (typeof detail === 'string') return new HttpError(status, detail)
  } catch {
    // Not one of the API's own error messages
  }
  return new HttpError(status, `Something went wrong (HTTP ${status})`)
}

export async function request(url: string, init?: RequestInit): Promise<Response> {
  const response = await fetch(url, init)
  if (!response.ok) throw toError(response.status, await response.text())
  return response
}

export function messageOf(e: unknown): string {
  return e instanceof HttpError ? e.message : 'Could not reach the server'
}
