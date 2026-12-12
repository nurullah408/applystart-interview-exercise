import type { ColumnDef } from '@tanstack/react-table'
import { AlertTriangle, ClipboardList, Hand, Search, Send, ShieldAlert, ShieldCheck, ShieldX, Upload } from 'lucide-react'
import { getRouteApi } from '@tanstack/react-router'
import { useMemo, useState } from 'react'
import DataTable from '@/components/data-table'
import { useDetail } from '@/lib/detail'
import type { ApplicationListItem } from '@/types'
import { EmptyState, ErrorAlert, PageHeader, TableSkeleton } from '@/components/feedback'
import ImportPanel from '@/components/import-panel'
import { ReadinessBadge, SubmissionBadge } from '@/components/status'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/components/ui/sheet'
import { errorText, useApplications, useLatestImport } from '@/lib/queries'
import { FILTER_KEYS, type Filter } from '@/lib/search'
import { useSearchBox } from '@/lib/use-search-box'
import { cn } from '@/lib/utils'

const attention = (a: ApplicationListItem) => ['Unconfirmed', 'Failed', 'RejectedByPartner'].includes(a.submissionStatus)
type FilterDef = { label: string; icon: typeof Send; tone: string; test: (a: ApplicationListItem) => boolean }
// A Record over every Filter value: adding a filter key without defining it here is a compile error.
const FILTER_DEFS: Record<Filter, FilterDef> = {
  all: { label: 'All applications', icon: ClipboardList, tone: 'text-foreground', test: () => true },
  ready: { label: 'Ready to send', icon: ShieldCheck, tone: 'text-success-ink', test: a => a.isReady === true },
  notready: { label: 'Not ready', icon: ShieldX, tone: 'text-danger-ink', test: a => a.isReady === false },
  hold: { label: 'On hold', icon: Hand, tone: 'text-warning-ink', test: a => a.onHold },
  attention: { label: 'Send needs attention', icon: ShieldAlert, tone: 'text-warning-ink', test: attention },
}
const FILTERS = (['all', ...FILTER_KEYS] as const).map(key => ({ key, ...FILTER_DEFS[key] }))

function OpenButton({ id, className, children }: { id: string; className?: string; children: React.ReactNode }) {
  const { openApplication } = useDetail()
  return <button type="button" onClick={e => { e.stopPropagation(); openApplication(id) }} className={cn('text-link underline-offset-2 hover:underline focus-visible:underline', className)}>{children}</button>
}

const COLUMNS: ColumnDef<ApplicationListItem>[] = [
  { id: 'case', header: 'Case', enableHiding: false,
    cell: ({ row: { original: a } }) => <OpenButton id={a.id} className="font-mono text-sm font-medium">{a.caseRef}</OpenButton> },
  { id: 'student', header: 'Student',
    cell: ({ row: { original: a } }) => (
      <><div className="font-medium">{a.applicantName ?? <span className="text-muted-foreground">No name</span>}</div>
        <div className="font-mono text-xs text-muted-foreground">{a.studentRef}</div></>) },
  { id: 'email', header: 'Email',
    cell: ({ row: { original: a } }) => a.applicantEmail ?? <span className="text-muted-foreground">No email</span> },
  { id: 'program', header: 'Program',
    cell: ({ row: { original: a } }) => a.program ?? <Badge variant="warning">Not resolved</Badge> },
  { id: 'readiness', header: 'Readiness', meta: { wrap: true },
    cell: ({ row: { original: a } }) => (
      <><ReadinessBadge ready={a.isReady} onHold={a.onHold} />
        {a.blockers.length > 0 && <p className="mt-1 text-xs text-muted-foreground">
          {a.blockers.slice(0, 2).map(b => b.title).join('; ')}{a.blockers.length > 2 ? `; and ${a.blockers.length - 2} more` : ''}</p>}</>) },
  { id: 'files', header: 'Files and notes',
    cell: ({ row: { original: a } }) => (
      <div className="text-sm">
        <div className={a.filesPresent < a.fileCount ? 'font-medium text-danger-ink' : 'text-muted-foreground'}>{a.filesPresent} of {a.fileCount} file{a.fileCount === 1 ? '' : 's'} on record</div>
        <div className="text-xs text-muted-foreground">{a.noteCount} note{a.noteCount === 1 ? '' : 's'}</div>
      </div>) },
  { id: 'status', header: 'Status',
    cell: ({ row: { original: a } }) => <SubmissionBadge status={a.submissionStatus} /> },
]

export default function ApplicationsPage() {
  const applications = useApplications()
  const { data, isPending: loading } = applications
  const error = errorText(applications.error)
  const lastImport = useLatestImport()
  const { openApplication } = useDetail()
  const route = getRouteApi('/_app/applications')
  const { filter: urlFilter, q: urlQ = '' } = route.useSearch()
  const navigate = route.useNavigate()
  const filter: Filter = urlFilter ?? 'all'
  const setFilter = (k: Filter) => void navigate({ search: prev => ({ ...prev, filter: k === 'all' ? undefined : k }), replace: true })
  const [q, setQ] = useSearchBox(urlQ, v => void navigate({ search: prev => ({ ...prev, q: v || undefined }), replace: true }))
  const [importOpen, setImportOpen] = useState(false)


  const rows = useMemo(() => {
    const test = FILTER_DEFS[filter].test
    const t = q.trim().toLowerCase()
    return (data ?? []).filter(test).filter(a =>
      !t || [a.caseRef, a.applicantName, a.applicantEmail, a.program, a.studentRef].some(v => v?.toLowerCase().includes(t)))
  }, [data, filter, q])


  // Chip counts depend only on the data, not on the search text, so typing does not recount.
  const counts = useMemo(() => Object.fromEntries(FILTERS.map(f => [f.key, (data ?? []).filter(f.test).length])) as Record<Filter, number>, [data])
  const needAPerson = (lastImport.data?.issues ?? []).filter(i => i.kind !== 'Merged').length

  return (
    <>
      <PageHeader title="Applications"
        description="Every student application and whether it can go to the partner. Use the filters to narrow the list."
        actions={<Button onClick={() => setImportOpen(true)}><Upload />Import</Button>} />
      <ErrorAlert error={error} />

      {needAPerson > 0 && (
        <Alert variant="warning" className="mb-5">
          <AlertTriangle />
          <AlertDescription className="flex flex-wrap items-center justify-between gap-2">
            <span>The last import left <b>{needAPerson}</b> record{needAPerson === 1 ? '' : 's'} that need a person.</span>
            <Button size="sm" variant="outline" onClick={() => setImportOpen(true)}>Review</Button>
          </AlertDescription>
        </Alert>
      )}

      {loading && !data && <TableSkeleton />}
      {data && data.length === 0 && (
        <EmptyState icon={ClipboardList} title="No applications yet">
          <p>Import the legacy export to get started.</p>
          <Button className="mt-3" onClick={() => setImportOpen(true)}><Upload />Import</Button>
        </EmptyState>
      )}

      {data && data.length > 0 && (
        <>
          <div className="mb-3 flex flex-wrap gap-2" role="group" aria-label="Filter applications">
            {FILTERS.map(f => {
              const n = counts[f.key]
              return (
                <button key={f.key} type="button" onClick={() => setFilter(f.key)} aria-pressed={filter === f.key}
                  className={cn('inline-flex items-center gap-2 rounded-full border px-3.5 py-1.5 text-sm transition-colors',
                    filter === f.key ? 'border-foreground bg-foreground text-background' : 'bg-card hover:bg-muted',
                    filter !== f.key && n === 0 && f.key !== 'all' && 'text-muted-foreground')}>
                  <f.icon className={cn('size-4', filter !== f.key && n > 0 && f.tone)} aria-hidden />
                  {f.label}
                  <span className="font-medium tabular-nums">{n}</span>
                </button>
              )
            })}
          </div>

          <DataTable columns={COLUMNS} data={rows} getRowId={a => a.id} storageKey="applications" onRowClick={a => openApplication(a.id)}
            toolbar={
              <div className="relative w-full max-w-sm">
                <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden />
                <Input className="pl-9" placeholder="Search case, student, email or program" value={q} onChange={e => setQ(e.target.value)} aria-label="Search applications" />
              </div>}
            empty={<>Nothing matches. <Button variant="link" className="h-auto p-0" onClick={() => { setQ(''); void navigate({ search: prev => ({ ...prev, filter: undefined, q: undefined }), replace: true }) }}>Clear filters</Button></>} />
        </>
      )}

      <Sheet open={importOpen} onOpenChange={setImportOpen}>
        <SheetContent side="right" className="w-full overflow-y-auto sm:max-w-3xl">
          <SheetHeader>
            <SheetTitle>Import</SheetTitle>
            <SheetDescription>Load the legacy spreadsheet, then see what needs a person.</SheetDescription>
          </SheetHeader>
          <div className="px-4 pb-8"><ImportPanel /></div>
        </SheetContent>
      </Sheet>
    </>
  )
}
