import { AlertTriangle, ExternalLink } from 'lucide-react'
import { api, type ProgramDetail } from '@/api'
import { useDetail } from '@/components/detail-context'
import { ErrorAlert } from '@/components/feedback'
import { DeadlineBadge, ReadinessBadge, SubmissionBadge } from '@/components/status'
import { Badge } from '@/components/ui/badge'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'
import { fmtDate, fmtDateTime, relativeDay } from '@/lib/format'
import { useLoad } from '@/lib/use-load'

const SOURCE_TEXT: Record<ProgramDetail['deadlineSource'], string> = {
  Api: 'Confirmed by the program directory.',
  ApiEstimated: 'Estimated from the nearest intake the directory lists. Check it with the university before relying on it.',
  Sample: 'Sample data that came with the system. Sync from the directory, then confirm it.',
}

function Body({ p }: { p: ProgramDetail }) {
  const { openApplication } = useDetail()
  const ready = p.applications.filter(a => a.isReady).length
  const unconfirmed = p.deadlineSource !== 'Api'
  const plain = p.aliases.filter(a => a.alsoMatches.length === 0)
  const shared = p.aliases.filter(a => a.alsoMatches.length > 0)
  return (
    <div className="space-y-7">
      <section aria-label="Deadline">
        <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
          <span className="font-heading text-xl font-medium tabular-nums">{fmtDate(p.deadline)}</span>
          <span className="text-sm text-muted-foreground">{relativeDay(p.deadline)}</span>
          <DeadlineBadge source={p.deadlineSource} />
        </div>
        <p className={cn('mt-2 max-w-prose border-l-2 pl-3 text-sm', unconfirmed ? 'border-warning text-warning-ink' : 'border-success text-muted-foreground')}>
          {SOURCE_TEXT[p.deadlineSource]} Applications to this program stop being ready when the date passes.
        </p>
        <p className="mt-2 text-xs text-muted-foreground">
          {p.syncedAt ? `Synced ${fmtDateTime(p.syncedAt)}.` : 'Never synced.'}{' '}
          {p.sourceUrl && <a href={p.sourceUrl} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1">View on StudyQA<ExternalLink className="size-3" aria-hidden /></a>}
        </p>
      </section>

      <section aria-labelledby="apps-h">
        <div className="mb-1 flex items-baseline justify-between gap-3">
          <h3 id="apps-h" className="text-base font-medium">Applications</h3>
          <span className="text-sm text-muted-foreground">{p.applications.length === 0 ? 'None yet' : `${p.applications.length} total, ${ready} ready`}</span>
        </div>
        {p.applications.length > 0 && (
          <ul className="divide-y border-y">
            {p.applications.map(a => (
              <li key={a.id}>
                <button type="button" onClick={() => openApplication(a.id)}
                  className="grid w-full grid-cols-[4.5rem_1fr_auto] items-center gap-x-4 gap-y-1 px-1 py-3 text-left transition-colors hover:bg-muted/60 focus-visible:bg-muted/60 focus-visible:outline-none">
                  <span className="font-mono text-sm font-medium text-link">{a.caseRef}</span>
                  <span className="min-w-0 text-sm"><span className="block truncate font-medium">{a.applicantName ?? 'No name'}</span>
                    <span className="block truncate text-xs text-muted-foreground">{a.applicantEmail ?? 'No email'}</span></span>
                  <span className="flex items-center gap-2"><ReadinessBadge ready={a.isReady} onHold={a.onHold} /><SubmissionBadge status={a.submissionStatus} /></span>
                </button>
              </li>
            ))}
          </ul>
        )}
      </section>

      <section aria-labelledby="alias-h" className="space-y-2">
        <h3 id="alias-h" className="text-sm font-medium text-muted-foreground">Written in the old spreadsheet as</h3>
        <ul className="flex flex-wrap gap-1.5">
          {plain.map(a => <li key={a.alias}><Badge variant="outline" className="font-normal">{a.alias}</Badge></li>)}
        </ul>
        {shared.map(a => (
          <p key={a.alias} className="flex max-w-prose items-start gap-2 text-sm text-warning-ink">
            <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden />
            <span><b className="font-medium">{a.alias}</b> also matches {a.alsoMatches.join(', ')}, so the import leaves a row with only that text for a person to decide.</span>
          </p>
        ))}
      </section>
    </div>
  )
}

export default function ProgramDialog({ id, onClose }: { id: string | null; onClose: () => void }) {
  return (
    <Dialog open={id !== null} onOpenChange={o => { if (!o) onClose() }}>
      <DialogContent className="max-h-[88vh] gap-6 overflow-y-auto p-7 sm:max-w-2xl">{id && <Loaded key={id} id={id} />}</DialogContent>
    </Dialog>
  )
}

function Loaded({ id }: { id: string }) {
  const { data, error, loading } = useLoad(() => api.program(id), [id])
  return (
    <>
      <DialogHeader>
        <DialogTitle className="text-2xl font-medium">{data?.name ?? 'Program'}</DialogTitle>
        <DialogDescription>{data?.country ?? (loading ? 'Loading…' : '')}</DialogDescription>
      </DialogHeader>
      <ErrorAlert error={error} />
      {loading && !data && <div className="space-y-3"><Skeleton className="h-8 w-1/2" /><Skeleton className="h-24 w-full" /><Skeleton className="h-32 w-full" /></div>}
      {data && <Body p={data} />}
    </>
  )
}
