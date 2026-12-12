import { createFileRoute, redirect } from '@tanstack/react-router'

// Import used to be a page; it is a drawer on the Applications page now.
export const Route = createFileRoute('/_app/import')({
  beforeLoad: () => { throw redirect({ to: '/applications', replace: true }) },
})
