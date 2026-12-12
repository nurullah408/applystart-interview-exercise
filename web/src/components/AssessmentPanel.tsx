import { Bot, FileText, RefreshCw, Sparkles, TextCursorInput, TriangleAlert } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { api, type Assessment, type Finding } from '@/api'
import { ErrorAlert } from '@/components/feedback'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { fmtDateTime } from '@/lib/format'
import { messageOf, useLoad } from '@/lib/use-load'

/** Jump to a note (id "N-04") or a record field (id "field-program") and flash it. */
export function jumpTo(type: 'note' | 'field', ref: string) {
  const el = document.getElementById(type === 'note' ? ref : `field-${ref}`)
  if (!el) return
  el.scrollIntoView({ behavior: 'smooth', block: 'center' })
  el.classList.remove('flash'); void el.offsetWidth; el.classList.add('flash')
}

const TONE = {
  warning: 'border-warning', danger: 'border-danger', info: 'border-info',
} as const

function Findings({ title, tone, items }: { title: string; tone: keyof typeof TONE; items: Finding[] }) {
  if (items.length === 0) return null
  return (
    <section aria-label={title} className="space-y-3">
      <h4 className="text-sm font-medium">{title} <span className="font-normal text-muted-foreground">({items.length})</span></h4>
      <ul className="space-y-4">
        {items.map((f, i) => (
          <li key={i} className={`max-w-prose border-l-2 pl-4 ${TONE[tone]}`}>
            <p className="text-sm">{f.summary}</p>
            <div className="mt-1.5 flex flex-wrap items-center gap-1.5 text-xs text-muted-foreground">
              From
              {f.evidence.map(e => (
                <button key={e.type + e.ref} type="button" onClick={() => jumpTo(e.type, e.ref)}
                  title={e.type === 'note' ? 'Jump to this note' : 'Jump to this field'}
                  className="inline-flex items-center gap-1 rounded-md bg-advisory-soft px-1.5 py-0.5 font-mono text-advisory-ink hover:bg-advisory/20">
                  {e.type === 'note' ? <FileText className="size-3" aria-hidden /> : <TextCursorInput className="size-3" aria-hidden />}{e.ref}
                </button>
              ))}
            </div>
          </li>
        ))}
      </ul>
    </section>
  )
}

/** What staff need to know, without an exception name. The raw reason stays available under "Technical detail". */
function friendly(reason: string | null): string {
  if (!reason) return 'Claude was not used, so this is a basic summary.'
  if (/401|unauthori[sz]ed|api[-_ ]key|credential|authenticat/i.test(reason)) return 'Claude is not set up on this server (no valid API key), so this is a basic summary.'
  if (/429|rate.?limit|overload/i.test(reason)) return 'Claude is busy right now, so this is a basic summary. Try again in a few minutes.'
  if (/time.?out|timed out/i.test(reason)) return 'Claude did not answer in time, so this is a basic summary.'
  return 'Claude could not be used for this one, so this is a basic summary.'
}

export default function AssessmentPanel({ id }: { id: string }) {
  const latest = useLoad(() => api.assessment(id), [id])
  const [fresh, setFresh] = useState<Assessment | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const a = fresh ?? latest.data

  async function generate(refresh: boolean) {
    setBusy(true); setError(null)
    try {
      const r = await api.makeAssessment(id, refresh)
      setFresh(r)
      toast.success(r.source === 'Claude' ? 'Assessment written by Claude' : 'Rule-based summary ready', { description: r.source === 'Rules' ? 'Claude was not used for this one.' : undefined })
    } catch (e) { setError(messageOf(e)); toast.error('Could not get an assessment') } finally { setBusy(false) }
  }

  const groups = a ? [
    { title: 'Follow up', tone: 'warning' as const, items: a.result.followUps },
    { title: 'Conflicting information', tone: 'danger' as const, items: a.result.conflicts },
    { title: 'Unclear', tone: 'info' as const, items: a.result.unclear },
  ] : []
  const empty = groups.filter(g => g.items.length === 0).map(g => g.title.toLowerCase())

  return (
    <section className="border-t pt-6" aria-labelledby="assessment-h">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2 id="assessment-h" className="flex items-center gap-2 text-base font-medium"><Sparkles className="size-4 text-advisory-ink" aria-hidden />Assessment</h2>
          <p className="mt-0.5 text-sm text-muted-foreground">Reads this record and its notes, and points out what still needs a person. Advisory only: it never changes readiness.</p>
        </div>
        <div className="flex gap-2">
          <Button size="sm" onClick={() => generate(false)} disabled={busy}><Bot />{busy ? 'Working…' : a ? 'Refresh assessment' : 'Get assessment'}</Button>
          {a && <Button size="sm" variant="ghost" onClick={() => generate(true)} disabled={busy} title="Ignore the saved result and ask again, even if nothing has changed"><RefreshCw />Ask again anyway</Button>}
        </div>
      </div>

      <ErrorAlert error={error ?? latest.error} />
      {latest.loading && !a && <Skeleton className="mt-4 h-24 w-full" />}
      {!a && !latest.loading && !error && <p className="mt-4 text-sm text-muted-foreground">No assessment yet.</p>}

      {a && (
        <div className="mt-5 space-y-6">
          {!a.isCurrent && (
            <p role="alert" className="flex max-w-prose items-start gap-2 border-l-2 border-danger pl-3 text-sm text-danger-ink"><TriangleAlert className="mt-0.5 size-4 shrink-0" aria-hidden />
              The record changed after this was written (a hold, a note, a file or a deadline). Do not rely on it: refresh the assessment.</p>
          )}
          {a.source === 'Rules' && (
            <div className="max-w-prose border-l-2 border-warning pl-3 text-sm text-warning-ink">
              <p>{friendly(a.fallbackReason)}</p>
              <p className="mt-1 text-muted-foreground">It flags notes that look open and obvious gaps, but cannot tell when a later note closed an earlier one, so read the note history.</p>
              {a.fallbackReason && <details className="mt-1 text-xs text-muted-foreground"><summary className="cursor-pointer">Technical detail</summary><p className="mt-1 break-all">{a.fallbackReason}</p></details>}
            </div>
          )}

          <p className="max-w-prose font-heading text-lg leading-snug">{a.result.overview}</p>

          <div className="space-y-6">
            {groups.map(g => <Findings key={g.title} {...g} />)}
            {empty.length > 0 && <p className="text-sm text-muted-foreground">Nothing found under {empty.join(', ')}.</p>}
          </div>

          <p className="text-xs text-muted-foreground">
            {a.source === 'Claude' ? `Written by Claude${a.model ? ` (${a.model})` : ''}` : 'Rule-based summary, not AI'}, {fmtDateTime(a.generatedAt)}.
            {' '}{a.notesConsidered} note{a.notesConsidered === 1 ? '' : 's'} read.
            {a.fromCache && a.isCurrent ? ' Saved result: nothing has changed since.' : ''}
            {a.droppedFindings > 0 ? ` ${a.droppedFindings} finding(s) were removed because they cited nothing that exists on this application.` : ''}
            {a.inputTokens != null ? ` ${a.inputTokens} tokens in, ${a.outputTokens} out.` : ''}
          </p>
        </div>
      )}
    </section>
  )
}
