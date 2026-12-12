import { createContext, useContext } from 'react'

/** Open the shared detail modal for a record. The provider that implements it is components/detail-context.tsx. */
export interface Detail {
  openApplication: (id: string) => void
  openProgram: (id: string) => void
}

export const Ctx = createContext<Detail | null>(null)
export function useDetail(): Detail {
  const c = useContext(Ctx)
  if (!c) throw new Error('useDetail must be used inside DetailProvider')
  return c
}
