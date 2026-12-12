import { RefreshCw } from 'lucide-react'
import { getRouteApi } from '@tanstack/react-router'
import type { ColumnDef } from '@tanstack/react-table'
import type { Report } from '@/types'
import DataTable from '@/components/data-table'
import { ErrorAlert, PageHeader, TableSkeleton } from '@/components/feedback'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { fmtDateTime } from '@/lib/format'
import { errorText, useReport } from '@/lib/queries'

const STATUS: Record<string, ['success' | 'warning' | 'danger' | 'muted', string]> = {
  all_ready: ['success', 'All ready'], some_ready: ['warning', 'Some ready'], none_ready: ['danger', 'None ready'], no_applications: ['muted', 'No applications'],
}

type ProgramLine = Report['programs'][number]
type ApplicantLine = Report['applicants'][number]

const PROGRAM_COLUMNS: ColumnDef<ProgramLine>[] = [
  { id: 'program', header: 'Program', enableHiding: false, cell: ({ row: { original: p } }) => <span className="font-medium">{p.program}</span> },
  { id: 'applications', header: 'Applications', meta: { align: 'right' }, cell: ({ row: { original: p } }) => <span className="tabular-nums">{p.applications}</span> },
  { id: 'ready', header: 'Ready', meta: { align: 'right' }, cell: ({ row: { original: p } }) => <span className="tabular-nums text-success-ink">{p.ready}</span> },
  { id: 'notReady', header: 'Not ready', meta: { align: 'right' }, cell: ({ row: { original: p } }) => <span className="tabular-nums text-danger-ink">{p.notReady}</span> },
  { id: 'multi', header: '2+ files', meta: { align: 'right' }, cell: ({ row: { original: p } }) => <span className="tabular-nums">{p.withMultipleFiles}</span> },
  { id: 'elsewhere', header: 'Also elsewhere', meta: { align: 'right', label: 'Also elsewhere (applicants who also apply to another program)' }, cell: ({ row: { original: p } }) => <span className="tabular-nums">{p.applicantsAlsoElsewhere}</span> },
  { id: 'multiElsewhere', header: '…with 2+ files', meta: { align: 'right', label: 'Also elsewhere, with 2+ files here' }, cell: ({ row: { original: p } }) => <span className="tabular-nums">{p.multiFileApplicantsAlsoElsewhere}</span> },
]

const APPLICANT_COLUMNS: ColumnDef<ApplicantLine>[] = [
  { id: 'student', header: 'Student', enableHiding: false, cell: ({ row: { original: a } }) => <span className="font-mono text-sm">{a.studentRef}</span> },
  { id: 'name', header: 'Name', cell: ({ row: { original: a } }) => <span className="font-medium">{a.fullName ?? '—'}</span> },
  { id: 'applications', header: 'Applications', meta: { align: 'right' }, cell: ({ row: { original: a } }) => <span className="tabular-nums">{a.applications}</span> },
  { id: 'ready', header: 'Ready', meta: { align: 'right' }, cell: ({ row: { original: a } }) => <span className="tabular-nums">{a.readyApplications}</span> },
  { id: 'status', header: 'Status', cell: ({ row: { original: a } }) => { const [variant, label] = STATUS[a.status] ?? ['muted', a.status]; return <Badge variant={variant}>{label}</Badge> } },
  { id: 'detail', header: 'Detail', meta: { wrap: true }, cell: ({ row: { original: a } }) => <span className="text-xs text-muted-foreground">{a.detail}</span> },
]

export default function ReportPage() {
  const route = getRouteApi('/_app/report')
  const { tab } = route.useSearch()
  const navigate = route.useNavigate()
  const report = useReport()
  const { data, isPending: loading, isFetching } = report
  const error = errorText(report.error)
  return (
    <>
      <PageHeader title="Report"
        description={<>Live results of the SQL in <code className="rounded bg-muted px-1 font-mono text-xs">db/report_programs.sql</code> and <code className="rounded bg-muted px-1 font-mono text-xs">db/report_applicants.sql</code>.{data && <> Generated {fmtDateTime(data.generatedAt)}.</>}</>}
        actions={<Button variant="outline" onClick={() => void report.refetch()} disabled={isFetching}><RefreshCw className={isFetching ? 'animate-spin' : ''} />Refresh</Button>} />
      <ErrorAlert error={error} />
      {loading && !data && <TableSkeleton />}
      {data && (
        <Tabs value={tab ?? 'programs'} onValueChange={v => void navigate({ search: prev => ({ ...prev, tab: v === 'programs' ? undefined : (v as typeof tab) }), replace: true })}>
          <TabsList><TabsTrigger value="programs">By program</TabsTrigger><TabsTrigger value="applicants">By applicant</TabsTrigger></TabsList>
          <TabsContent value="programs" className="mt-4">
            <DataTable columns={PROGRAM_COLUMNS} data={data.programs} getRowId={p => p.program} storageKey="report.programs" />
          </TabsContent>
          <TabsContent value="applicants" className="mt-4">
            <DataTable columns={APPLICANT_COLUMNS} data={data.applicants} getRowId={a => a.studentRef} storageKey="report.applicants" />
          </TabsContent>
        </Tabs>
      )}
    </>
  )
}
