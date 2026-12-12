import { CheckCircle2, FileSpreadsheet, GitMerge, Upload } from 'lucide-react'
import { useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { toast } from 'sonner'
import { api, type ImportCounts, type ImportIssue, type ImportReport } from '@/api'
import { EmptyState, ErrorAlert, PageHeader, TableSkeleton } from '@/components/feedback'
import { ReadinessBadge } from '@/components/status'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { fmtDateTime } from '@/lib/format'
import { messageOf, useLoad } from '@/lib/use-load'

const COUNTS: { key: keyof ImportCounts; label: string; hint: string }[] = [
  { key: 'imported', label: 'Imported', hint: 'new applications' },
  { key: 'updated', label: 'Updated', hint: 'changed since last run' },
  { key: 'unchanged', label: 'Unchanged', hint: 'already up to date' },
  { key: 'merged', label: 'Merged', hint: 'duplicates combined' },
  { key: 'rejected', label: 'Rejected', hint: 'could not be imported' },
  { key: 'unresolved', label: 'Unresolved', hint: 'needs a person' },
]
const KIND: Record<string, 'info' | 'danger' | 'warning' | 'muted'> = { Merged: 'info', Rejected: 'danger', Unresolved: 'warning', OrphanNote: 'warning', OrphanFile: 'warning' }

export default function ImportPage() {
  const latest = useLoad(() => api.latestImport())
  const [report, setReport] = useState<ImportReport | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [fileName, setFileName] = useState('')
  const fileRef = useRef<HTMLInputElement>(null)

  async function run(fn: () => Promise<ImportReport>) {
    setBusy(true); setError(null)
    try {
      const r = await fn(); setReport(r); await latest.reload()
      toast.success(r.imported === 0 && r.updated === 0 ? 'Nothing changed' : 'Import finished',
        { description: `${r.imported} imported · ${r.updated} updated · ${r.unchanged} unchanged` })
    } catch (e) { setError(messageOf(e)); toast.error('Import failed') } finally { setBusy(false) }
  }

  const counts: (ImportCounts & { sourceFilename: string; issues: ImportIssue[] }) | null = report ?? latest.data

  return (
    <>
      <PageHeader title="Import" description="Reads the legacy spreadsheet without changing it, merges duplicates, flags what it cannot place, then checks readiness for every application. Running it again with the same file changes nothing." />

      <Card className="mb-6">
        <CardHeader><CardTitle>Run an import</CardTitle><CardDescription>Use the export bundled with the project, or upload another .xlsx.</CardDescription></CardHeader>
        <CardContent className="flex flex-wrap items-center gap-3">
          <Button onClick={() => run(api.importBundled)} disabled={busy}><FileSpreadsheet />{busy ? 'Importing…' : 'Import the bundled export'}</Button>
          <span className="text-sm text-muted-foreground">or</span>
          <Input ref={fileRef} type="file" accept=".xlsx" disabled={busy} aria-label="Workbook to upload" className="max-w-xs" onChange={e => setFileName(e.target.files?.[0]?.name ?? '')} />
          <Button variant="outline" disabled={busy || !fileName} onClick={() => {
            const f = fileRef.current?.files?.[0]
            if (f) void run(() => api.importFile(f)); else setError('Choose an .xlsx workbook first.')
          }}><Upload />Upload and import</Button>
        </CardContent>
      </Card>
      <ErrorAlert error={error} title="Import failed" />
      <ErrorAlert error={latest.error} />

      {latest.loading && !counts && <TableSkeleton rows={4} />}
      {!counts && !latest.loading && <EmptyState icon={FileSpreadsheet} title="Nothing imported yet">Run the import above to load the applications.</EmptyState>}

      {counts && (
        <>
          <div className="mb-3 flex flex-wrap items-baseline gap-x-3">
            <h2 className="text-lg font-medium">{report ? 'This run' : 'Latest run'}</h2>
            <span className="text-sm text-muted-foreground">{counts.sourceFilename}{!report && latest.data ? ` · ${fmtDateTime(latest.data.startedAt)}` : ''}</span>
          </div>
          <div className="mb-4 grid grid-cols-2 gap-3 md:grid-cols-6">
            {COUNTS.map(c => (
              <div key={c.key} className="rounded-xl border bg-card p-3.5 shadow-card">
                <div className="text-xs font-medium text-muted-foreground">{c.label}</div>
                <div className="font-heading text-3xl font-medium">{counts[c.key]}</div>
                <div className="text-xs text-muted-foreground">{c.hint}</div>
              </div>
            ))}
          </div>
          {report && counts.imported === 0 && counts.updated === 0 &&
            <Alert variant="success" className="mb-4"><CheckCircle2 /><AlertDescription>Nothing changed: every record was already up to date.</AlertDescription></Alert>}

          <Card className="mb-6">
            <CardHeader><CardTitle className="flex items-center gap-2"><GitMerge className="size-4" aria-hidden />Needs a person ({counts.issues.length})</CardTitle>
              <CardDescription>Records the import merged, rejected or could not place. Nothing here was guessed.</CardDescription></CardHeader>
            <CardContent>
              {counts.issues.length === 0 ? <p className="text-sm text-muted-foreground">No issues.</p> : (
                <Table>
                  <TableHeader><TableRow><TableHead>Kind</TableHead><TableHead>Where</TableHead><TableHead>Record</TableHead><TableHead>What to do</TableHead></TableRow></TableHeader>
                  <TableBody>
                    {counts.issues.map((i, n) => (
                      <TableRow key={n}>
                        <TableCell><Badge variant={KIND[i.kind] ?? 'muted'}>{i.kind}</Badge></TableCell>
                        <TableCell className="text-sm text-muted-foreground">{i.sheet} row {i.row}</TableCell>
                        <TableCell className="font-mono text-sm">{i.subjectRef ?? '—'}</TableCell>
                        <TableCell className="whitespace-normal">{i.reason}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              )}
            </CardContent>
          </Card>
        </>
      )}

      {report && (
        <Card>
          <CardHeader><CardTitle>Readiness after import</CardTitle><CardDescription>Checked automatically for every application.</CardDescription></CardHeader>
          <CardContent>
            <Table>
              <TableHeader><TableRow><TableHead>Case</TableHead><TableHead>Student</TableHead><TableHead>Program</TableHead><TableHead>Change</TableHead><TableHead>Readiness</TableHead></TableRow></TableHeader>
              <TableBody>
                {report.applications.map(a => (
                  <TableRow key={a.id}>
                    <TableCell className="font-mono"><Link to={`/applications/${a.id}`}>{a.caseRef}</Link></TableCell>
                    <TableCell>{a.applicantName ?? '—'}</TableCell>
                    <TableCell>{a.program ?? <span className="text-muted-foreground">not resolved</span>}</TableCell>
                    <TableCell><Badge variant="muted">{a.change}</Badge></TableCell>
                    <TableCell className="whitespace-normal"><ReadinessBadge ready={a.isReady} />
                      {a.blockers.map(b => <div key={b.id} className="mt-0.5 text-xs text-muted-foreground">{b.id}: {b.message}</div>)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </CardContent>
        </Card>
      )}
    </>
  )
}
