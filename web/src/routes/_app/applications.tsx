import { createFileRoute } from '@tanstack/react-router'
import { applicationsSearch } from '@/lib/search'
import ApplicationsPage from '@/pages/applications-page'

export const Route = createFileRoute('/_app/applications')({ validateSearch: applicationsSearch, component: ApplicationsPage })
