import { ExternalLink, GraduationCap, RefreshCw } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { api, type SyncReport } from '@/api'
import { EmptyState, ErrorAlert, PageHeader, TableSkeleton } from '@/components/feedback'
import { DeadlineBadge } from '@/components/status'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { fmtDateTime } from '@/lib/format'
import { messageOf, useLoad } from '@/lib/use-load'

export default function ProgramsPage() {
  const { data, error, loading, reload } = useLoad(() => api.programs())
  const [syncing, setSyncing] = useState(false)
  const [syncError, setSyncError] = useState<string | null>(null)
  const [report, setReport] = useState<SyncReport | null>(null)

  async function sync() {
    setSyncing(true); setSyncError(null)
    try {
      const r = await api.syncPrograms(); setReport(r); await reload()
      if (r.rateLimited) toast.warning('Rate limit reached', { description: 'Existing deadlines were kept. Try again later.' })
      else toast.success('Deadlines synced', { description: `${r.updated} updated, ${r.unchanged} unchanged` })
    } catch (e) { setSyncError(messageOf(e)); toast.error('Sync failed') } finally { setSyncing(false) }
  }

  return (
    <>
      <PageHeader title="Programs"
        description="Deadlines come from the StudyQA programme directory and drive the “deadline not passed” rule. A changed deadline re-checks the affected applications."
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
      <ErrorAlert error={error} />
      {loading && !data && <TableSkeleton rows={6} />}
      {data && data.length === 0 && <EmptyState icon={GraduationCap} title="No programs yet">Programs are created on the first run of the API.</EmptyState>}
      {data && data.length > 0 && (
        <Card><CardContent className="pt-2">
          <Table>
            <TableHeader><TableRow><TableHead>Program</TableHead><TableHead>Country</TableHead><TableHead>Deadline</TableHead><TableHead>Source</TableHead><TableHead>Last synced</TableHead></TableRow></TableHeader>
            <TableBody>
              {data.map(p => (
                <TableRow key={p.id}>
                  <TableCell className="font-medium">{p.sourceUrl
                    ? <a href={p.sourceUrl} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1">{p.name}<ExternalLink className="size-3" aria-hidden /></a> : p.name}</TableCell>
                  <TableCell>{p.country ?? '—'}</TableCell>
                  <TableCell className="tabular-nums">{p.deadline}</TableCell>
                  <TableCell><DeadlineBadge source={p.deadlineSource} /></TableCell>
                  <TableCell className="text-sm text-muted-foreground">{fmtDateTime(p.syncedAt)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
          <p className="mt-3 text-xs text-muted-foreground">Estimated and sample deadlines are not confirmed by the university. Check them before relying on them. Programme data courtesy of StudyQA.</p>
        </CardContent></Card>
      )}
    </>
  )
}
