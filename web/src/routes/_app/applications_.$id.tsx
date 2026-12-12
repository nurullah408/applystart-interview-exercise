import { createFileRoute, redirect } from '@tanstack/react-router'

// An application used to have a page of its own; its detail is a modal now.
export const Route = createFileRoute('/_app/applications_/$id')({
  beforeLoad: ({ params }) => { throw redirect({ to: '/applications', search: { application: params.id }, replace: true }) },
})
