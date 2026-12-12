import { createContext, useCallback, useContext, useMemo, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import ApplicationDialog from '@/components/ApplicationDialog'
import ProgramDialog from '@/components/ProgramDialog'

interface Detail {
  openApplication: (id: string) => void
  openProgram: (id: string) => void
  /** Bumps whenever something changed inside a detail modal (hold, send), so lists behind it can reload. */
  version: number
  changed: () => void
}

const Ctx = createContext<Detail | null>(null)
export function useDetail(): Detail {
  const c = useContext(Ctx)
  if (!c) throw new Error('useDetail must be used inside DetailProvider')
  return c
}

/**
 * Every row or link that leads to an application or a program opens the same modal.
 * The open modal lives in the address (?application=… and ?program=…), so it can be linked to,
 * Back closes it, and a modal opened from another modal stacks on top of it.
 */
export function DetailProvider({ children }: { children: React.ReactNode }) {
  const [params, setParams] = useSearchParams()
  const [version, setVersion] = useState(0)
  const application = params.get('application'), program = params.get('program')

  const set = useCallback((key: string, id: string | null) => {
    setParams(prev => { const n = new URLSearchParams(prev); if (id) n.set(key, id); else n.delete(key); return n })
  }, [setParams])

  const value = useMemo<Detail>(() => ({
    openApplication: id => set('application', id),
    openProgram: id => set('program', id),
    version, changed: () => setVersion(v => v + 1),
  }), [set, version])

  return (
    <Ctx.Provider value={value}>
      {children}
      <ProgramDialog id={program} onClose={() => set('program', null)} />
      <ApplicationDialog id={application} onClose={() => set('application', null)} />
    </Ctx.Provider>
  )
}
