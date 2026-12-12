import type { ColumnDef } from '@tanstack/react-table'
import { GraduationCap, RefreshCw, Search } from 'lucide-react'
import { useEffect, useState } from 'react'
import { toast } from 'sonner'
import { api, type ProgramRow, type SyncReport } from '@/api'
import DataTable from '@/components/DataTable'
import { EmptyState, ErrorAlert, PageHeader, TableSkeleton } from '@/components/feedback'
import { useDetail } from '@/components/detail-context'
import { DeadlineBadge } from '@/components/status'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { fmtDateTime, relativeDay } from '@/lib/format'
import { messageOf, useLoad } from '@/lib/use-load'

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
  const [input, setInput] = useState('')
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(10)
  const { openProgram } = useDetail()
  const { data, error, loading, reload } = useLoad(() => api.programs(search, page, pageSize), [search, page, pageSize])
  const [syncing, setSyncing] = useState(false)
  const [syncError, setSyncError] = useState<string | null>(null)
  const [report, setReport] = useState<SyncReport | null>(null)

  // Wait for a pause in typing before searching, and start from page 1 for every new search.
  useEffect(() => {
    const t = setTimeout(() => { setSearch(input.trim()); setPage(1) }, 300)
    return () => clearTimeout(t)
  }, [input])

  async function sync() {
    setSyncing(true); setSyncError(null)
    try {
      const r = await api.syncPrograms(); setReport(r); await reload()
      if (r.rateLimited) toast.warning('Rate limit reached', { description: 'Existing deadlines were kept. Try again later.' })
      else toast.success('Deadlines synced', { description: `${r.updated} updated, ${r.unchanged} unchanged` })
    } catch (e) { setSyncError(messageOf(e)); toast.error('Sync failed') } finally { setSyncing(false) }
  }

  const total = data?.total ?? 0
  const current = data?.pageNumber ?? page

  return (
    <>
      <PageHeader title="Programs"
        description="The programs applications are matched to, and the deadlines that decide whether they can be sent. Select a program to see its detail."
        actions={<Button onClick={sync} disabled={syncing}><RefreshCw className={syncing ? 'animate-spin' : ''} />{syncing ? 'Syncing…' : 'Sync deadlines'}</Button>} />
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
          pagination={{ page: current, pageSize, total, onPage: setPage, onPageSize: n => { setPageSize(n); setPage(1) } }} />
      )}
      <p className="mt-3 text-xs text-muted-foreground">Estimated and sample deadlines are not confirmed by the university. Programme data courtesy of StudyQA.</p>

    </>
  )
}
