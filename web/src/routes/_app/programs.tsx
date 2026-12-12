import { createFileRoute } from '@tanstack/react-router'
import { programsSearch } from '@/lib/search'
import ProgramsPage from '@/pages/programs-page'

export const Route = createFileRoute('/_app/programs')({ validateSearch: programsSearch, component: ProgramsPage })
