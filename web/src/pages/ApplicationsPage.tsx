import {
  flexRender, getCoreRowModel, useReactTable, type ColumnDef, type VisibilityState,
} from '@tanstack/react-table'
import { AlertTriangle, ClipboardList, Columns3, Hand, Search, Send, ShieldAlert, ShieldCheck, ShieldX, Upload } from 'lucide-react'
import { useEffect, useMemo, useRef, useState } from 'react'
import { useDetail } from '@/components/detail-context'
import { api, type ApplicationListItem } from '@/api'
import { EmptyState, ErrorAlert, PageHeader, TableSkeleton } from '@/components/feedback'
import ImportPanel from '@/components/ImportPanel'
import { ReadinessBadge, SubmissionBadge } from '@/components/status'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  DropdownMenu, DropdownMenuCheckboxItem, DropdownMenuContent, DropdownMenuLabel, DropdownMenuSeparator, DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { Input } from '@/components/ui/input'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/components/ui/sheet'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { useLoad } from '@/lib/use-load'
import { cn } from '@/lib/utils'

type Filter = 'all' | 'ready' | 'notready' | 'hold' | 'attention'
const attention = (a: ApplicationListItem) => ['Unconfirmed', 'Failed', 'RejectedByPartner'].includes(a.submissionStatus)
const FILTERS: { key: Filter; label: string; icon: typeof Send; tone: string; test: (a: ApplicationListItem) => boolean }[] = [
  { key: 'all', label: 'All applications', icon: ClipboardList, tone: 'text-foreground', test: () => true },
  { key: 'ready', label: 'Ready to send', icon: ShieldCheck, tone: 'text-success-ink', test: a => a.isReady === true },
  { key: 'notready', label: 'Not ready', icon: ShieldX, tone: 'text-danger-ink', test: a => a.isReady === false },
  { key: 'hold', label: 'On hold', icon: Hand, tone: 'text-warning-ink', test: a => a.onHold },
  { key: 'attention', label: 'Send needs attention', icon: ShieldAlert, tone: 'text-warning-ink', test: attention },
]

// Columns staff can show or hide. Case is always shown so a row can always be identified and opened.
function OpenButton({ id, className, children }: { id: string; className?: string; children: React.ReactNode }) {
  const { openApplication } = useDetail()
  return <button type="button" onClick={e => { e.stopPropagation(); openApplication(id) }} className={cn('text-link underline-offset-2 hover:underline focus-visible:underline', className)}>{children}</button>
}

const COLUMNS: ColumnDef<ApplicationListItem>[] = [
  { id: 'case', header: 'Case', enableHiding: false, meta: { label: 'Case' },
    cell: ({ row: { original: a } }) => <OpenButton id={a.id} className="font-mono text-sm font-medium">{a.caseRef}</OpenButton> },
  { id: 'student', header: 'Student', meta: { label: 'Student' },
    cell: ({ row: { original: a } }) => (
      <><div className="font-medium">{a.applicantName ?? <span className="text-muted-foreground">No name</span>}</div>
        <div className="font-mono text-xs text-muted-foreground">{a.studentRef}</div></>) },
  { id: 'email', header: 'Email', meta: { label: 'Email' },
    cell: ({ row: { original: a } }) => a.applicantEmail ?? <span className="text-muted-foreground">No email</span> },
  { id: 'program', header: 'Program', meta: { label: 'Program' },
    cell: ({ row: { original: a } }) => a.program ?? <Badge variant="warning">Not resolved</Badge> },
  { id: 'readiness', header: 'Readiness', meta: { label: 'Readiness', wrap: true },
    cell: ({ row: { original: a } }) => (
      <><ReadinessBadge ready={a.isReady} onHold={a.onHold} />
        {a.blockers.length > 0 && <p className="mt-1 text-xs text-muted-foreground">
          {a.blockers.slice(0, 2).map(b => b.title).join('; ')}{a.blockers.length > 2 ? `; and ${a.blockers.length - 2} more` : ''}</p>}</>) },
  { id: 'files', header: 'Files and notes', meta: { label: 'Files and notes' },
    cell: ({ row: { original: a } }) => (
      <div className="text-sm">
        <div className={a.filesPresent < a.fileCount ? 'font-medium text-danger-ink' : 'text-muted-foreground'}>{a.filesPresent} of {a.fileCount} file{a.fileCount === 1 ? '' : 's'} on record</div>
        <div className="text-xs text-muted-foreground">{a.noteCount} note{a.noteCount === 1 ? '' : 's'}</div>
      </div>) },
  { id: 'status', header: 'Status', meta: { label: 'Status' },
    cell: ({ row: { original: a } }) => <SubmissionBadge status={a.submissionStatus} /> },
]

const STORAGE_KEY = 'applystart.applications.columns'
const DEFAULT_VISIBILITY: VisibilityState = { case: true, student: true, email: true, program: true, readiness: true, files: true, status: true }

function loadVisibility(): VisibilityState {
  try { return { ...DEFAULT_VISIBILITY, ...JSON.parse(localStorage.getItem(STORAGE_KEY) ?? '{}') } } catch { return DEFAULT_VISIBILITY }
}

export default function ApplicationsPage() {
  const { data, error, loading, reload } = useLoad(() => api.applications())
  const lastImport = useLoad(() => api.latestImport())
  const { openApplication, version } = useDetail()
  const first = useRef(true)
  // Something changed inside an application modal (a hold, a send): refresh the list behind it.
  useEffect(() => { if (first.current) { first.current = false; return } void reload(); void lastImport.reload() }, [version]) // eslint-disable-line react-hooks/exhaustive-deps
  const [filter, setFilter] = useState<Filter>('all')
  const [q, setQ] = useState('')
  const [importOpen, setImportOpen] = useState(false)
  const [visibility, setVisibility] = useState<VisibilityState>(loadVisibility)

  useEffect(() => { localStorage.setItem(STORAGE_KEY, JSON.stringify(visibility)) }, [visibility])

  const rows = useMemo(() => {
    const test = FILTERS.find(f => f.key === filter)!.test
    const t = q.trim().toLowerCase()
    return (data ?? []).filter(test).filter(a =>
      !t || [a.caseRef, a.applicantName, a.applicantEmail, a.program, a.studentRef].some(v => v?.toLowerCase().includes(t)))
  }, [data, filter, q])

  const table = useReactTable({
    data: rows, columns: COLUMNS, getCoreRowModel: getCoreRowModel(),
    state: { columnVisibility: visibility }, onColumnVisibilityChange: setVisibility, getRowId: a => a.id,
  })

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
              const n = data.filter(f.test).length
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

          <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
            <div className="relative w-full max-w-sm">
              <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden />
              <Input className="pl-9" placeholder="Search case, student, email or program" value={q} onChange={e => setQ(e.target.value)} aria-label="Search applications" />
            </div>
            <DropdownMenu>
              <DropdownMenuTrigger asChild><Button variant="outline"><Columns3 />Columns</Button></DropdownMenuTrigger>
              <DropdownMenuContent align="end" className="w-52">
                <DropdownMenuLabel>Show columns</DropdownMenuLabel>
                <DropdownMenuSeparator />
                {table.getAllColumns().filter(c => c.getCanHide()).map(c => (
                  <DropdownMenuCheckboxItem key={c.id} checked={c.getIsVisible()} onCheckedChange={v => c.toggleVisibility(!!v)} onSelect={e => e.preventDefault()}>
                    {(c.columnDef.meta as { label: string }).label}
                  </DropdownMenuCheckboxItem>
                ))}
                <DropdownMenuSeparator />
                <button type="button" className="w-full rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent" onClick={() => setVisibility(DEFAULT_VISIBILITY)}>Show all</button>
              </DropdownMenuContent>
            </DropdownMenu>
          </div>

          <div className="overflow-hidden rounded-xl border bg-card shadow-card">
            <Table>
              <TableHeader>
                {table.getHeaderGroups().map(hg => (
                  <TableRow key={hg.id} className="bg-muted/50 hover:bg-muted/50">
                    {hg.headers.map(h => <TableHead key={h.id}>{flexRender(h.column.columnDef.header, h.getContext())}</TableHead>)}
                  </TableRow>
                ))}
              </TableHeader>
              <TableBody>
                {table.getRowModel().rows.map(r => (
                  <TableRow key={r.id} className="cursor-pointer" onClick={() => openApplication(r.original.id)}>
                    {r.getVisibleCells().map(c => (
                      <TableCell key={c.id} className={(c.column.columnDef.meta as { wrap?: boolean } | undefined)?.wrap ? 'whitespace-normal' : undefined}>
                        {flexRender(c.column.columnDef.cell, c.getContext())}
                      </TableCell>
                    ))}
                  </TableRow>
                ))}
                {rows.length === 0 && (
                  <TableRow><TableCell colSpan={table.getVisibleLeafColumns().length} className="py-10 text-center text-muted-foreground">
                    Nothing matches. <Button variant="link" className="h-auto p-0" onClick={() => { setFilter('all'); setQ('') }}>Clear filters</Button>
                  </TableCell></TableRow>
                )}
              </TableBody>
            </Table>
          </div>
        </>
      )}

      <Sheet open={importOpen} onOpenChange={setImportOpen}>
        <SheetContent side="right" className="w-full overflow-y-auto sm:max-w-3xl">
          <SheetHeader>
            <SheetTitle>Import</SheetTitle>
            <SheetDescription>Load the legacy spreadsheet, then see what needs a person.</SheetDescription>
          </SheetHeader>
          <div className="px-4 pb-8"><ImportPanel onImported={() => { void reload(); void lastImport.reload() }} /></div>
        </SheetContent>
      </Sheet>
    </>
  )
}
