import { createFileRoute, redirect } from '@tanstack/react-router'
import { signInSearch } from '@/lib/search'
import SignInPage from '@/pages/sign-in-page'
import { returnTo, useAuth } from '@/stores/auth'

export const Route = createFileRoute('/sign-in')({
  validateSearch: signInSearch,
  // Someone who is already signed in has nothing to do here: send them on.
  beforeLoad: ({ search }) => { if (useAuth.getState().user) throw redirect({ to: returnTo(search.redirect), replace: true }) },
  component: SignInPage,
})
