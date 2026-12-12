import { createFileRoute, redirect } from '@tanstack/react-router'
import Shell from '@/components/shell'
import { useAuth } from '@/stores/auth'

// A pathless layout around every staff page (the "_" in the file name keeps it out of the address).
// Nothing under it is reachable without a signed-in user; the guard remembers where the person was going.
export const Route = createFileRoute('/_app')({
  beforeLoad: ({ location }) => {
    if (!useAuth.getState().user) throw redirect({ to: '/sign-in', search: { redirect: location.href } })
  },
  component: Shell,
})
