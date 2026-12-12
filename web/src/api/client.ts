import { useAuth } from '@/stores/auth'

// One wrapper that understands every non-200 shape the API returns. Resource files (applications.ts, ...) only describe endpoints.
export class ApiError extends Error {
  status: number
  blockers: { id: string; message: string | null }[]
  constructor(status: number, message: string, blockers: { id: string; message: string | null }[] = []) {
    super(message)
    this.status = status
    this.blockers = blockers
  }
}

export async function request<T>(method: string, path: string, body?: unknown): Promise<T | null> {
  const isForm = body instanceof FormData
  let res: Response
  try {
    const { token } = useAuth.getState()
    res = await fetch(path, {
      method,
      headers: { ...(body !== undefined && !isForm && { 'Content-Type': 'application/json' }), ...(token && { Authorization: `Bearer ${token}` }) },
      body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
    })
  } catch {
    throw new ApiError(0, 'Cannot reach the staff API. Is it running on port 5181?')
  }
  if (res.status === 204) return null                       // e.g. "no assessment yet": there is no body to parse
  const text = await res.text()
  let data: unknown = null
  try { data = text ? JSON.parse(text) : null } catch { /* not JSON */ }
  if (res.ok) return data as T
  if (res.status === 401) useAuth.getState().signOut()          // the session is no longer valid: the router sends the user to sign in

  const d = (data ?? {}) as { error?: string; detail?: string; title?: string; blockers?: { id: string; message: string | null }[] }
  const msg = d.error ?? d.detail ?? d.title ??
    (res.status === 404 ? 'Not found.' : `The server answered ${res.status}${res.statusText ? ' ' + res.statusText : ''}.`)
  throw new ApiError(res.status, msg, d.blockers ?? [])
}

export const get = <T>(path: string) => request<T>('GET', path)
