import { CheckCircle2, FileSpreadsheet, Upload } from 'lucide-react'
import { useRef, useState } from 'react'
import type { ColumnDef } from '@tanstack/react-table'
import DataTable from '@/components/DataTable'
import { useDetail } from '@/components/detail-context'
import { toast } from 'sonner'
import { api, type ImportCounts, type ImportIssue, type ImportReport } from '@/api'

type ImportedApp = ImportReport['applications'][number]
import { EmptyState, ErrorAlert, TableSkeleton } from '@/components/feedback'
import IssueGroups from '@/components/IssueGroups'
import { ReadinessBadge } from '@/components/status'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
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

const COLUMNS: ColumnDef<ImportedApp>[] = [
  { id: 'case', header: 'Case', enableHiding: false, cell: ({ row: { original: a } }) => <span className="font-mono text-link">{a.caseRef}</span> },
  { id: 'student', header: 'Student', cell: ({ row: { original: a } }) => <><div className="font-medium">{a.applicantName ?? '—'}</div><div className="text-xs text-muted-foreground">{a.applicantEmail ?? 'no email'}</div></> },
  { id: 'program', header: 'Program', cell: ({ row: { original: a } }) => a.program ?? <span className="text-muted-foreground">not resolved</span> },
  { id: 'change', header: 'Change', cell: ({ row: { original: a } }) => <Badge variant="muted">{a.change}</Badge> },
  { id: 'readiness', header: 'Readiness', meta: { wrap: true },
    cell: ({ row: { original: a } }) => <><ReadinessBadge ready={a.isReady} />{a.blockers.map(b => <div key={b.id} className="mt-0.5 text-xs text-muted-foreground">{b.id}: {b.message}</div>)}</> },
]

export default function ImportPanel({ onImported }: { onImported?: () => void }) {
  const { openApplication } = useDetail()
  const latest = useLoad(() => api.latestImport())
  const [report, setReport] = useState<ImportReport | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [fileName, setFileName] = useState('')
  const fileRef = useRef<HTMLInputElement>(null)

  async function run(fn: () => Promise<ImportReport>) {
    setBusy(true); setError(null)
    try {
      const r = await fn(); setReport(r); await latest.reload(); onImported?.()
      toast.success(r.imported === 0 && r.updated === 0 ? 'Nothing changed' : 'Import finished',
        { description: `${r.imported} imported · ${r.updated} updated · ${r.unchanged} unchanged` })
    } catch (e) { setError(messageOf(e)); toast.error('Import failed') } finally { setBusy(false) }
  }

  const counts: (ImportCounts & { sourceFilename: string; issues: ImportIssue[] }) | null = report ?? latest.data

  return (
    <>
      <Card className="mb-6">
        <CardHeader><CardTitle>Run an import</CardTitle><CardDescription>Reads the spreadsheet without changing it, merges duplicates and flags what it cannot place. Running it again with the same file changes nothing.</CardDescription></CardHeader>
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

          <h2 className="mb-1 text-lg font-medium">Needs a person ({counts.issues.filter(i => i.kind !== 'Merged').length})</h2>
          <p className="mb-4 text-sm text-muted-foreground">Everything the import could not decide for itself, with who it is about and what to do next. Nothing was guessed.</p>
          <div className="mb-6"><IssueGroups issues={counts.issues} /></div>
        </>
      )}

      {report && (
        <Card>
          <CardHeader><CardTitle>Readiness after import</CardTitle><CardDescription>Checked automatically for every application.</CardDescription></CardHeader>
          <CardContent>
            <DataTable columns={COLUMNS} data={report.applications} getRowId={a => a.id} storageKey="import.applications" onRowClick={a => openApplication(a.id)} />
          </CardContent>
        </Card>
      )}
    </>
  )
}
