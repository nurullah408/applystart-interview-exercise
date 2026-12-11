import { useCallback, useEffect, useState } from 'react'
import { ApiError } from '@/api'

export const messageOf = (e: unknown) => (e instanceof ApiError || e instanceof Error ? e.message : 'Something went wrong.')

export function useLoad<T>(fn: () => Promise<T>, deps: unknown[] = []) {
  const [data, setData] = useState<T | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const run = useCallback(async () => {
    setLoading(true)
    try { setData(await fn()); setError(null) } catch (e) { setError(messageOf(e)) } finally { setLoading(false) }
  }, deps)
  useEffect(() => { void run() }, [run])
  return { data, error, loading, reload: run, setData }
}
