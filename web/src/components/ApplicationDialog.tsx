import { CheckCircle2, FileCheck2, FileWarning, ShieldAlert, TriangleAlert } from 'lucide-react'
import { api, type ApplicationDetail } from '@/api'
import AssessmentPanel from '@/components/AssessmentPanel'
import DetailModal from '@/components/DetailModal'
import { useDetail } from '@/components/detail-context'
import HoldPanel from '@/components/HoldPanel'
import { DeadlineBadge } from '@/components/status'
import SubmitPanel from '@/components/SubmitPanel'
import { Badge } from '@/components/ui/badge'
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
    <section aria-labelledby="record-h">
      <h2 id="record-h" className="text-base font-medium">Record</h2>
      <p className="mb-2 text-sm text-muted-foreground">As imported. The program deadline is the one that counts.</p>
      <dl className="divide-y border-y">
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
        <Row name="legacy_progress" label="Old progress">{a.legacyProgress ?? missing} <span className="text-xs text-muted-foreground">(for information only)</span></Row>
        <Row name="hold" label="Hold">{a.hold.onHold ? `On hold: ${a.hold.reason}` : 'None'}</Row>
        <Row name="import_issues" label="Import issues">{a.importIssues.length === 0 ? 'None' : <ul className="space-y-1">{a.importIssues.map(i => <li key={i}>{i}</li>)}</ul>}</Row>
      </dl>
      <h3 id="field-files" className="anchor-target mt-5 mb-2 text-sm font-medium">Files</h3>
      {a.files.length === 0 ? <p className="text-sm text-muted-foreground">No files listed.</p> : (
        <ul className="space-y-1.5">{a.files.map(f => (
          <li key={f.filename} className="flex items-center justify-between gap-2 text-sm">
            <span className="flex min-w-0 items-center gap-2 break-all">{f.isPresent ? <FileCheck2 className="size-4 shrink-0 text-success-ink" aria-hidden /> : <FileWarning className="size-4 shrink-0 text-danger-ink" aria-hidden />}{f.filename}</span>
            {f.isPresent ? <Badge variant="success">On file</Badge> : <Badge variant="danger">Missing</Badge>}
          </li>
        ))}</ul>
      )}
    </section>
  )
}

type Reason = ApplicationDetail['readiness']['blockers'][number]

/** One group of readiness reasons. The group says once what it means; each item carries only its own icon, title and message. */
function Reasons({ tone, heading, hint, items }: { tone: 'danger' | 'warning'; heading: string; hint: string; items: Reason[] }) {
  if (items.length === 0) return null
  const Icon = tone === 'danger' ? ShieldAlert : TriangleAlert
  const box = tone === 'danger' ? 'border-danger bg-card' : 'border-warning bg-warning-soft'
  const ink = tone === 'danger' ? 'text-danger-ink' : 'text-warning-ink'
  return (
    <div className={`rounded-lg border-l-4 px-4 py-3 ${box}`}>
      <h3 className={`text-sm font-medium ${ink}`}>{heading}</h3>
      <p className="text-xs text-muted-foreground">{hint}</p>
      <ul className="mt-3 space-y-3">
        {items.map(r => (
          <li key={r.id} className="flex gap-2.5">
            <Icon className={`mt-0.5 size-4 shrink-0 ${ink}`} aria-hidden />
            <div className="min-w-0 text-sm">
              <p className="font-semibold">{r.title} <span className="font-mono text-xs font-normal text-muted-foreground">{r.id}</span></p>
              <p className="max-w-prose text-foreground/80">{r.message}</p>
            </div>
          </li>
        ))}
      </ul>
    </div>
  )
}

/** The decision this modal exists for. The band says whether the application can go out; what needs attention sits underneath, grouped by how serious it is. */
function Verdict({ a }: { a: ApplicationDetail }) {
  const { isReady, blockers, warnings, checkedAt } = a.readiness
  const tone = isReady === null ? 'border-border bg-muted/40' : isReady ? 'border-success bg-success-soft' : 'border-danger bg-danger-soft'
  const Icon = isReady ? CheckCircle2 : ShieldAlert
  const headline = isReady === null ? 'Not checked yet'
    : isReady ? 'Ready to send'
    : a.hold.onHold && blockers.length === 1 ? 'On hold' : `Not ready: ${blockers.length} thing${blockers.length === 1 ? '' : 's'} to fix`
  const ink = isReady === null ? 'text-foreground' : isReady ? 'text-success-ink' : 'text-danger-ink'
  return (
    <section aria-labelledby="verdict-h" className={`mb-8 space-y-4 rounded-xl border-l-4 p-5 ${tone}`}>
      <div className="flex flex-wrap items-start justify-between gap-2">
        <h2 id="verdict-h" className={`flex items-center gap-2.5 font-heading text-2xl font-medium ${ink}`}><Icon className="size-6" aria-hidden />{headline}</h2>
        <p className="text-sm text-muted-foreground">Checked {fmtDateTime(checkedAt)}</p>
      </div>
      {isReady === null && <p className="text-sm text-muted-foreground">Run an import to check this application.</p>}
      <Reasons tone="danger" heading="Fix before sending" hint="Sending is blocked until these are fixed." items={blockers} />
      <Reasons tone="warning" heading={warnings.length === 1 ? 'One thing to check' : `${warnings.length} things to check`}
        hint={isReady ? 'These do not stop it being sent.' : 'These do not block sending, but look at them too.'} items={warnings} />
      <p className="text-xs text-muted-foreground">Notes and the assessment never change this result.</p>
    </section>
  )
}

export default function ApplicationDialog({ id, onClose }: { id: string | null; onClose: () => void }) {
  return id ? <Loaded key={id} id={id} onClose={onClose} /> : null
}

function Loaded({ id, onClose }: { id: string; onClose: () => void }) {
  const { changed } = useDetail()
  const { data: a, error, loading, reload } = useLoad(() => api.application(id), [id])
  const onChanged = () => { void reload(); changed() }

  return (
    <DetailModal size="lg" onClose={onClose}
      title={a?.applicant.fullName ?? (a ? 'Unnamed student' : 'Application')}
      badge={a && <span className="rounded-md bg-muted px-2 py-0.5 font-mono text-sm">{a.caseRef}</span>}
      subtitle={a ? <>{a.applicant.email ?? 'No email'}<span className="mx-2 text-border" aria-hidden>|</span>{a.program?.name ?? 'Program not resolved'}</> : loading ? 'Loading…' : null}
      loading={loading && !a} error={!a && !loading ? (error ?? 'Not found.') : null}>
      {a && <>
      <Verdict a={a} />

      <div className="mb-10 grid gap-x-10 gap-y-8 lg:grid-cols-[1fr_22rem]">
        <section aria-labelledby="notes-h" className="self-start">
          <h2 id="notes-h" className="text-base font-medium">Notes <span className="font-normal text-muted-foreground">({a.notes.length})</span></h2>
          <p className="mb-4 text-sm text-muted-foreground">Times are as written in the old spreadsheet. Notes with the same time are not in a known order.</p>
          {a.notes.length === 0 && <p className="text-sm text-muted-foreground">No notes on this application.</p>}
          <ol className="timeline space-y-5">
            {a.notes.map(n => (
              <li key={n.ref} id={n.ref} className="anchor-target relative rounded-md px-1">
                <span className="timeline-dot" aria-hidden />
                <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                  <Badge variant="outline" className="font-mono">{n.ref}</Badge>
                  <span>{fmtLegacyTime(n.loggedAt)}</span>
                  <span>by {n.initials ?? 'unknown'}</span>
                </div>
                <p className="mt-1 max-w-prose text-sm">{n.text}</p>
              </li>
            ))}
          </ol>
        </section>
        <div className="space-y-6">
          <SubmitPanel app={a} onChanged={onChanged} />
          <HoldPanel app={a} onChanged={onChanged} />
          <Record a={a} />
        </div>
      </div>

      <AssessmentPanel key={`${a.id}:${a.readiness.checkedAt}`} id={a.id} />
      </>}
    </DetailModal>
  )
}
