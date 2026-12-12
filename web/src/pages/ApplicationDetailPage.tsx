import { ArrowLeft, CheckCircle2, FileCheck2, FileWarning, ScrollText, ShieldAlert, TriangleAlert } from 'lucide-react'
import { Link, useParams } from 'react-router-dom'
import { api, type ApplicationDetail } from '@/api'
import AssessmentPanel from '@/components/AssessmentPanel'
import { ErrorAlert, TableSkeleton } from '@/components/feedback'
import HoldPanel from '@/components/HoldPanel'
import { DeadlineBadge, ReadinessBadge } from '@/components/status'
import SubmitPanel from '@/components/SubmitPanel'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { fmtDateTime, fmtLegacyTime } from '@/lib/format'
import { useLoad } from '@/lib/use-load'

function Row({ name, label, children }: { name: string; label: string; children: React.ReactNode }) {
  return (
    <div className="grid grid-cols-[8.5rem_1fr] gap-2 py-2 text-sm">
      <dt className="text-muted-foreground">{label}</dt>
      <dd id={`field-${name}`} className="anchor-target min-w-0 break-words rounded px-1">{children}</dd>
    </div>
  )
}

function Record({ a }: { a: ApplicationDetail }) {
  const missing = <span className="text-muted-foreground">(missing)</span>
  return (
    <Card>
      <CardHeader><CardTitle>Record</CardTitle><CardDescription>As imported. Program deadline is the one that counts.</CardDescription></CardHeader>
      <CardContent>
        <dl className="divide-y">
          <Row name="applicant.name" label="Student">{a.applicant.fullName ?? missing} <span className="font-mono text-xs text-muted-foreground">{a.applicant.studentRef}</span></Row>
          <Row name="applicant.email" label="Email">{a.applicant.email ?? missing}</Row>
          <Row name="program" label="Program">
            {a.program
              ? <><div>{a.program.name}</div><div className="mt-1 flex flex-wrap items-center gap-2 text-xs text-muted-foreground">Deadline {a.program.deadline} <DeadlineBadge source={a.program.deadlineSource} /></div></>
              : <Badge variant="warning">Not resolved</Badge>}
          </Row>
          <Row name="legacy_target_deadline" label="Old sheet target">
            {a.legacyTargetDeadline ?? missing}
            {a.program && a.legacyTargetDeadline && a.legacyTargetDeadline !== a.program.deadline &&
              <div className="text-xs text-muted-foreground">Differs from the program deadline.</div>}
          </Row>
          <Row name="tracked_since" label="Tracked since">{a.trackedSince ?? missing}</Row>
          <Row name="legacy_progress" label="Old progress">{a.legacyProgress ?? missing} <span className="text-xs text-muted-foreground">(informational)</span></Row>
          <Row name="hold" label="Hold">{a.hold.onHold ? `On hold: ${a.hold.reason}` : 'none'}</Row>
          <Row name="import_issues" label="Import issues">{a.importIssues.length === 0 ? 'none' : a.importIssues.join(' | ')}</Row>
        </dl>
        <h3 id="field-files" className="anchor-target mt-4 mb-2 text-sm font-medium">Files</h3>
        {a.files.length === 0 ? <p className="text-sm text-muted-foreground">No files listed.</p> : (
          <ul className="space-y-1.5">{a.files.map(f => (
            <li key={f.filename} className="flex items-center justify-between gap-2 rounded-lg border p-2 text-sm">
              <span className="flex min-w-0 items-center gap-2 break-all">{f.isPresent ? <FileCheck2 className="size-4 shrink-0 text-success-ink" aria-hidden /> : <FileWarning className="size-4 shrink-0 text-danger-ink" aria-hidden />}{f.filename}</span>
              {f.isPresent ? <Badge variant="success">present</Badge> : <Badge variant="danger">missing</Badge>}
            </li>
          ))}</ul>
        )}
      </CardContent>
    </Card>
  )
}

export default function ApplicationDetailPage() {
  const { id = '' } = useParams()
  const { data: a, error, loading, reload } = useLoad(() => api.application(id), [id])

  if (loading && !a) return <TableSkeleton rows={8} />
  if (error || !a) return <><Link to="/applications" className="inline-flex items-center gap-1 text-sm"><ArrowLeft className="size-4" />Applications</Link><ErrorAlert error={error ?? 'Not found.'} /></>

  return (
    <>
      <Link to="/applications" className="mb-3 inline-flex items-center gap-1 text-sm"><ArrowLeft className="size-4" aria-hidden />Applications</Link>
      <div className="mb-6 flex flex-wrap items-center gap-3">
        <h1 className="text-2xl font-medium">{a.applicant.fullName ?? 'Unnamed student'}</h1>
        <span className="rounded-md bg-muted px-2 py-0.5 font-mono text-sm">{a.caseRef}</span>
        <ReadinessBadge ready={a.readiness.isReady} onHold={a.hold.onHold} />
      </div>

      <Card className="mb-6">
        <CardHeader>
          <CardTitle className="flex items-center gap-2"><ShieldAlert className="size-4" aria-hidden />Readiness</CardTitle>
          <CardDescription>Checked {fmtDateTime(a.readiness.checkedAt)}. Notes and the assessment below never change this result.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-3">
          {a.readiness.isReady === null && <p className="text-muted-foreground">Readiness has not been checked yet. Run an import.</p>}
          {a.readiness.isReady === true && a.readiness.warnings.length === 0 &&
            <Alert variant="success"><CheckCircle2 /><AlertTitle>Ready to send</AlertTitle><AlertDescription>All required checks pass.</AlertDescription></Alert>}
          {a.readiness.isReady === true && a.readiness.warnings.length > 0 &&
            <Alert variant="success"><CheckCircle2 /><AlertTitle>Ready to send</AlertTitle><AlertDescription>All required checks pass. There are warnings below.</AlertDescription></Alert>}
          {a.readiness.blockers.map(r => (
            <Alert key={r.id} variant="destructive"><ShieldAlert />
              <AlertTitle><span className="font-mono">{r.id}</span> · {r.title}</AlertTitle><AlertDescription>{r.message}<span className="mt-1 block text-xs">Blocking: fix before sending.</span></AlertDescription></Alert>
          ))}
          {a.readiness.warnings.map(r => (
            <Alert key={r.id} variant="warning"><TriangleAlert />
              <AlertTitle><span className="font-mono">{r.id}</span> · {r.title}</AlertTitle><AlertDescription>{r.message}<span className="mt-1 block text-xs">Warning: it can still be sent.</span></AlertDescription></Alert>
          ))}
        </CardContent>
      </Card>

      <div className="mb-6 grid gap-6 lg:grid-cols-[1fr_22rem]">
        <Card className="self-start">
          <CardHeader>
            <CardTitle className="flex items-center gap-2"><ScrollText className="size-4" aria-hidden />Notes ({a.notes.length})</CardTitle>
            <CardDescription>Times are as written in the old spreadsheet. Notes with the same time are not in a known order.</CardDescription>
          </CardHeader>
          <CardContent>
            {a.notes.length === 0 && <p className="text-sm text-muted-foreground">No notes on this application.</p>}
            <ol className="timeline space-y-5">
              {a.notes.map(n => (
                <li key={n.ref} id={n.ref} className="anchor-target relative rounded-md px-1">
                  <span className="timeline-dot" aria-hidden />
                  <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                    <Badge variant="outline" className="font-mono">{n.ref}</Badge><span>{fmtLegacyTime(n.loggedAt)}</span><span>· {n.initials ?? '?'}</span>
                  </div>
                  <p className="mt-1 text-sm">{n.text}</p>
                </li>
              ))}
            </ol>
          </CardContent>
        </Card>
        <div className="space-y-6">
          <Record a={a} />
          <HoldPanel app={a} onChanged={reload} />
          <SubmitPanel app={a} onChanged={reload} />
        </div>
      </div>

      <AssessmentPanel key={`${a.id}:${a.readiness.checkedAt}`} id={a.id} />
    </>
  )
}
