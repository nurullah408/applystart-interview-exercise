import { RefreshCw } from 'lucide-react'
import { api } from '@/api'
import { ErrorAlert, PageHeader, TableSkeleton } from '@/components/feedback'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { Tabs, TabsContent, TabsList, TabsTrigger } from '@/components/ui/tabs'
import { fmtDateTime } from '@/lib/format'
import { useLoad } from '@/lib/use-load'

const STATUS: Record<string, ['success' | 'warning' | 'danger' | 'muted', string]> = {
  all_ready: ['success', 'All ready'], some_ready: ['warning', 'Some ready'], none_ready: ['danger', 'None ready'], no_applications: ['muted', 'No applications'],
}

export default function ReportPage() {
  const { data, error, loading, reload } = useLoad(() => api.report())
  return (
    <>
      <PageHeader title="Report"
        description={<>Live results of the SQL in <code className="rounded bg-muted px-1 font-mono text-xs">db/report_programs.sql</code> and <code className="rounded bg-muted px-1 font-mono text-xs">db/report_applicants.sql</code>.{data && <> Generated {fmtDateTime(data.generatedAt)}.</>}</>}
        actions={<Button variant="outline" onClick={reload}><RefreshCw />Refresh</Button>} />
      <ErrorAlert error={error} />
      {loading && !data && <TableSkeleton />}
      {data && (
        <Tabs defaultValue="programs">
          <TabsList><TabsTrigger value="programs">By program</TabsTrigger><TabsTrigger value="applicants">By applicant</TabsTrigger></TabsList>
          <TabsContent value="programs">
            <Card><CardContent className="pt-2">
              <Table>
                <TableHeader><TableRow>
                  <TableHead>Program</TableHead><TableHead className="text-right">Applications</TableHead><TableHead className="text-right">Ready</TableHead><TableHead className="text-right">Not ready</TableHead>
                  <TableHead className="text-right">2+ files</TableHead>
                  <TableHead className="text-right" title="Applicants of this program who also apply to another program">Also elsewhere</TableHead>
                  <TableHead className="text-right" title="The same, only for applicants whose application here has more than one file">…with 2+ files</TableHead>
                </TableRow></TableHeader>
                <TableBody>
                  {data.programs.map(p => (
                    <TableRow key={p.program}>
                      <TableCell className="font-medium">{p.program}</TableCell>
                      <TableCell className="text-right tabular-nums">{p.applications}</TableCell>
                      <TableCell className="text-right tabular-nums text-success-ink">{p.ready}</TableCell>
                      <TableCell className="text-right tabular-nums text-danger-ink">{p.notReady}</TableCell>
                      <TableCell className="text-right tabular-nums">{p.withMultipleFiles}</TableCell>
                      <TableCell className="text-right tabular-nums">{p.applicantsAlsoElsewhere}</TableCell>
                      <TableCell className="text-right tabular-nums">{p.multiFileApplicantsAlsoElsewhere}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </CardContent></Card>
          </TabsContent>
          <TabsContent value="applicants">
            <Card><CardContent className="pt-2">
              <Table>
                <TableHeader><TableRow><TableHead>Student</TableHead><TableHead>Name</TableHead><TableHead className="text-right">Applications</TableHead><TableHead className="text-right">Ready</TableHead><TableHead>Status</TableHead><TableHead>Detail</TableHead></TableRow></TableHeader>
                <TableBody>
                  {data.applicants.map(a => {
                    const [variant, label] = STATUS[a.status] ?? ['muted', a.status]
                    return (
                      <TableRow key={a.studentRef}>
                        <TableCell className="font-mono text-sm">{a.studentRef}</TableCell><TableCell className="font-medium">{a.fullName ?? '—'}</TableCell>
                        <TableCell className="text-right tabular-nums">{a.applications}</TableCell><TableCell className="text-right tabular-nums">{a.readyApplications}</TableCell>
                        <TableCell><Badge variant={variant}>{label}</Badge></TableCell>
                        <TableCell className="whitespace-normal text-xs text-muted-foreground">{a.detail}</TableCell>
                      </TableRow>
                    )
                  })}
                </TableBody>
              </Table>
            </CardContent></Card>
          </TabsContent>
        </Tabs>
      )}
    </>
  )
}
