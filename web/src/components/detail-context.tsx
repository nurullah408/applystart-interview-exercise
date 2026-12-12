import { useCallback, useMemo } from 'react'
import { rootRouteId, useNavigate, useSearch } from '@tanstack/react-router'
import type { ModalSearch } from '@/lib/search'
import ApplicationDialog from '@/components/application-dialog'
import ProgramDialog from '@/components/program-dialog'
import { Ctx, type Detail } from '@/lib/detail'

/**
 * Every row or link that leads to an application or a program opens the same modal.
 * The open modal lives in the address (?application=… and ?program=…, typed on the root route), so it can be linked to,
 * Back closes it, and a modal opened from another modal stacks on top of it.
 */
export function DetailProvider({ children }: { children: React.ReactNode }) {
  // Subscribe to the two modal params only, so a search or page change elsewhere does not re-render this.
  const application = useSearch({ from: rootRouteId, select: s => s.application })
  const program = useSearch({ from: rootRouteId, select: s => s.program })
  const navigate = useNavigate()

  const set = useCallback((key: keyof ModalSearch, id: string | null) => {
    // Keep every other search param (filters, page) and change only the modal one.
    void navigate({ to: '.', search: prev => ({ ...prev, [key]: id ?? undefined }), resetScroll: false })
  }, [navigate])

  const value = useMemo<Detail>(() => ({
    openApplication: id => set('application', id),
    openProgram: id => set('program', id),
  }), [set])

  return (
    <Ctx.Provider value={value}>
      {children}
      <ProgramDialog id={program ?? null} onClose={() => set('program', null)} />
      <ApplicationDialog id={application ?? null} onClose={() => set('application', null)} />
    </Ctx.Provider>
  )
}
