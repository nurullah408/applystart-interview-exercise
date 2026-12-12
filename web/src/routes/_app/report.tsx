import { createFileRoute } from '@tanstack/react-router'
import { reportSearch } from '@/lib/search'
import ReportPage from '@/pages/report-page'

export const Route = createFileRoute('/_app/report')({ validateSearch: reportSearch, component: ReportPage })
