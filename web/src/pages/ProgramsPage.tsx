import { ChevronLeft, ChevronRight, GraduationCap, RefreshCw, Search } from 'lucide-react'
import { useEffect, useState } from 'react'
import { toast } from 'sonner'
import { api, type SyncReport } from '@/api'
import { EmptyState, ErrorAlert, PageHeader, TableSkeleton } from '@/components/feedback'
import { useDetail } from '@/components/detail-context'
import { DeadlineBadge } from '@/components/status'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { fmtDateTime, relativeDay } from '@/lib/format'
import { messageOf, useLoad } from '@/lib/use-load'

const PAGE_SIZES = [5, 10, 25, 50]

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
  const pages = Math.max(1, Math.ceil(total / pageSize))
  const from = total === 0 ? 0 : (current - 1) * pageSize + 1
  const to = Math.min(total, current * pageSize)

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

      <div className="mb-4 relative max-w-sm">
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
        <Card className="gap-0 overflow-hidden p-0">
          <Table>
            <TableHeader>
              <TableRow className="bg-muted/50 hover:bg-muted/50">
                <TableHead>Program</TableHead><TableHead>Country</TableHead><TableHead>Deadline</TableHead><TableHead>Source</TableHead>
                <TableHead className="text-right">Applications</TableHead><TableHead className="hidden lg:table-cell">Last synced</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {data.items.map(p => (
                <TableRow key={p.id} className="cursor-pointer" onClick={() => openProgram(p.id)}>
                  <TableCell className="font-medium">
                    <button type="button" className="text-left underline-offset-2 hover:underline focus-visible:underline" onClick={e => { e.stopPropagation(); openProgram(p.id) }}>{p.name}</button>
                  </TableCell>
                  <TableCell>{p.country ?? '—'}</TableCell>
                  <TableCell><div className="tabular-nums">{p.deadline}</div><div className="text-xs text-muted-foreground">{relativeDay(p.deadline)}</div></TableCell>
                  <TableCell><DeadlineBadge source={p.deadlineSource} /></TableCell>
                  <TableCell className="text-right tabular-nums">{p.applications}{p.applications > 0 && <span className="text-xs text-muted-foreground"> · {p.ready} ready</span>}</TableCell>
                  <TableCell className="hidden text-sm text-muted-foreground lg:table-cell">{fmtDateTime(p.syncedAt)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>

          <div className="flex flex-wrap items-center justify-between gap-3 border-t px-4 py-3 text-sm">
            <span className="text-muted-foreground" aria-live="polite">Showing {from}–{to} of {total}</span>
            <div className="flex flex-wrap items-center gap-4">
              <label className="flex items-center gap-2 text-muted-foreground">Per page
                <Select value={String(pageSize)} onValueChange={v => { setPageSize(Number(v)); setPage(1) }}>
                  <SelectTrigger className="w-[4.5rem]" aria-label="Programs per page"><SelectValue /></SelectTrigger>
                  <SelectContent>{PAGE_SIZES.map(n => <SelectItem key={n} value={String(n)}>{n}</SelectItem>)}</SelectContent>
                </Select>
              </label>
              <nav className="flex items-center gap-2" aria-label="Pagination">
                <Button variant="outline" size="sm" disabled={current <= 1} onClick={() => setPage(current - 1)}><ChevronLeft />Previous</Button>
                <span className="tabular-nums text-muted-foreground">Page {current} of {pages}</span>
                <Button variant="outline" size="sm" disabled={current >= pages} onClick={() => setPage(current + 1)}>Next<ChevronRight /></Button>
              </nav>
            </div>
          </div>
        </Card>
      )}
      <p className="mt-3 text-xs text-muted-foreground">Estimated and sample deadlines are not confirmed by the university. Programme data courtesy of StudyQA.</p>

    </>
  )
}
