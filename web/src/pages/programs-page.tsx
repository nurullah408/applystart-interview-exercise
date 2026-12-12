import type { ColumnDef } from '@tanstack/react-table'
import { GraduationCap, RefreshCw, Search } from 'lucide-react'
import { getRouteApi } from '@tanstack/react-router'
import { toast } from 'sonner'
import type { ProgramRow } from '@/types'
import DataTable from '@/components/data-table'
import { EmptyState, ErrorAlert, PageHeader, TableSkeleton } from '@/components/feedback'
import { useDetail } from '@/lib/detail'
import { DeadlineBadge } from '@/components/status'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { fmtDateTime, relativeDay } from '@/lib/format'
import { errorText, usePrograms, useSyncPrograms } from '@/lib/queries'
import { useSearchBox } from '@/lib/use-search-box'

const COLUMNS: ColumnDef<ProgramRow>[] = [
  { id: 'program', header: 'Program', enableHiding: false, cell: ({ row: { original: p } }) => <span className="font-medium">{p.name}</span> },
  { id: 'country', header: 'Country', cell: ({ row: { original: p } }) => p.country ?? '—' },
  { id: 'deadline', header: 'Deadline', cell: ({ row: { original: p } }) => <><div className="tabular-nums">{p.deadline}</div><div className="text-xs text-muted-foreground">{relativeDay(p.deadline)}</div></> },
  { id: 'source', header: 'Source', cell: ({ row: { original: p } }) => <DeadlineBadge source={p.deadlineSource} /> },
  { id: 'applications', header: 'Applications', meta: { align: 'right' },
    cell: ({ row: { original: p } }) => <span className="tabular-nums">{p.applications}{p.applications > 0 && <span className="text-xs text-muted-foreground"> ({p.ready} ready)</span>}</span> },
  { id: 'synced', header: 'Last synced', meta: { hideBelow: 'lg' }, cell: ({ row: { original: p } }) => <span className="text-sm text-muted-foreground">{fmtDateTime(p.syncedAt)}</span> },
]

export default function ProgramsPage() {
  const route = getRouteApi('/_app/programs')
  const { q: search = '', page = 1, size: pageSize = 10 } = route.useSearch()
  const navigate = route.useNavigate()
  // A new search starts again from page 1.
  const [input, setInput] = useSearchBox(search, v => void navigate({ search: prev => ({ ...prev, q: v || undefined, page: undefined }), replace: true }))
  const { openProgram } = useDetail()
  const programs = usePrograms(search, page, pageSize)
  const { data, isPending: loading } = programs
  const error = errorText(programs.error)
  const sync = useSyncPrograms()
  const syncing = sync.isPending
  const syncError = errorText(sync.error)
  const report = sync.data ?? null

  function runSync() {
    sync.mutate(undefined, {
      onSuccess: r => {
        if (r.rateLimited) toast.warning('Rate limit reached', { description: 'Existing deadlines were kept. Try again later.' })
        else toast.success('Deadlines synced', { description: `${r.updated} updated, ${r.unchanged} unchanged` })
      },
      onError: () => toast.error('Sync failed'),
    })
  }

  const total = data?.total ?? 0
  const current = data?.pageNumber ?? page

  return (
    <>
      <PageHeader title="Programs"
        description="The programs applications are matched to, and the deadlines that decide whether they can be sent. Select a program to see its detail."
        actions={<Button onClick={runSync} disabled={syncing}><RefreshCw className={syncing ? 'animate-spin' : ''} />{syncing ? 'Syncing…' : 'Sync deadlines'}</Button>} />
      <p className="-mt-3 mb-5 text-sm text-muted-foreground">A sync makes about 12 calls to a public API that allows 60 an hour, so run it when you need it.</p>

      <ErrorAlert error={syncError} title="Sync failed" />
      {report && (
        <Alert variant={report.rateLimited || report.problems ? 'warning' : 'info'} className="mb-5">
          <AlertDescription>
            <p>{report.updated} updated, {report.unchanged} unchanged, {report.problems} with problems.{report.rateLimited && ' The rate limit was reached; existing deadlines were kept.'}</p>
            {report.items.filter(i => i.message).map(i => <p key={i.program} className="text-xs">{i.program}: {i.message}</p>)}
          </AlertDescription>
        </Alert>
      )}

      <div className="relative mb-3 max-w-sm">
        <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden />
        <Input className="pl-9" placeholder="Search name, country or spelling (e.g. ASU)" value={input} onChange={e => setInput(e.target.value)} aria-label="Search programs" />
      </div>

      <ErrorAlert error={error} />
      {loading && !data && <TableSkeleton rows={6} />}
      {data && total === 0 && (
        <EmptyState icon={GraduationCap} title={search ? 'No program matches' : 'No programs yet'}>
          {search ? <>Nothing matches “{search}”. <Button variant="link" className="h-auto p-0" onClick={() => setInput('')}>Clear the search</Button></> : 'Programs are created on the first run of the API.'}
        </EmptyState>
      )}

      {data && total > 0 && (
        <DataTable columns={COLUMNS} data={data.items} getRowId={p => p.id} storageKey="programs" onRowClick={p => openProgram(p.id)}
          pagination={{ page: current, pageSize, total,
            onPage: p => void navigate({ search: prev => ({ ...prev, page: p > 1 ? p : undefined }) }),
            onPageSize: n => void navigate({ search: prev => ({ ...prev, size: n === 10 ? undefined : (n as typeof pageSize), page: undefined }) }) }} />
      )}
      <p className="mt-3 text-xs text-muted-foreground">Estimated and sample deadlines are not confirmed by the university. Programme data courtesy of StudyQA.</p>

    </>
  )
}
