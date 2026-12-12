import { Bot, FileText, RefreshCw, Sparkles, TextCursorInput, TriangleAlert } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { api, type Assessment, type Finding } from '@/api'
import { ErrorAlert } from '@/components/feedback'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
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

function Findings({ title, tone, items, empty }: { title: string; tone: string; items: Finding[]; empty: string }) {
  return (
    <section aria-label={title}>
      <h3 className={`mb-2 flex items-center gap-2 text-sm font-medium ${tone}`}>{title}<span className="rounded-full bg-card px-1.5 text-xs text-muted-foreground">{items.length}</span></h3>
      {items.length === 0 ? <p className="text-sm text-muted-foreground">{empty}</p> : (
        <ul className="space-y-2.5">
          {items.map((f, i) => (
            <li key={i} className="rounded-lg border bg-card p-3 text-sm shadow-card">
              <p>{f.summary}</p>
              <div className="mt-2 flex flex-wrap items-center gap-1.5">
                <span className="text-xs text-muted-foreground">Based on</span>
                {f.evidence.map(e => (
                  <button key={e.type + e.ref} type="button" onClick={() => jumpTo(e.type, e.ref)}
                    title={e.type === 'note' ? 'Jump to this note' : 'Jump to this field'}
                    className="inline-flex items-center gap-1 rounded-md border border-advisory/40 bg-advisory-soft px-1.5 py-0.5 font-mono text-xs text-advisory-ink hover:bg-advisory/20">
                    {e.type === 'note' ? <FileText className="size-3" aria-hidden /> : <TextCursorInput className="size-3" aria-hidden />}{e.ref}
                  </button>
                ))}
              </div>
            </li>
          ))}
        </ul>
      )}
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

  return (
    <section className="advisory-frame p-5" aria-label="Assessment">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <Badge variant="advisory"><Sparkles />Advisory only, does not change readiness</Badge>
          <h2 className="mt-2 text-lg font-medium">Assessment of this application and its notes</h2>
          <p className="text-sm text-muted-foreground">Reads this record and every note on it, and points out what still needs a person.</p>
        </div>
        <div className="flex gap-2">
          <Button onClick={() => generate(false)} disabled={busy}><Bot />{busy ? 'Working…' : a ? 'Refresh assessment' : 'Get assessment'}</Button>
          {a && <Button variant="outline" onClick={() => generate(true)} disabled={busy} title="Ignore the saved result and ask again, even if nothing has changed"><RefreshCw />Ask again anyway</Button>}
        </div>
      </div>

      <ErrorAlert error={error ?? latest.error} />
      {latest.loading && !a && <Skeleton className="mt-4 h-24 w-full" />}
      {!a && !latest.loading && !error && <p className="mt-4 text-sm text-muted-foreground">No assessment yet.</p>}

      {a && (
        <div className="mt-4 space-y-4">
          <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
            {a.source === 'Claude'
              ? <Badge variant="advisory"><Bot />Written by Claude{a.model ? ` (${a.model})` : ''}</Badge>
              : <Badge variant="warning"><TriangleAlert />Rule-based summary, not AI</Badge>}
            <span>{fmtDateTime(a.generatedAt)}. {a.notesConsidered} note{a.notesConsidered === 1 ? '' : 's'} read.
              {a.fromCache && a.isCurrent ? ' Saved result: nothing has changed since.' : ''}</span>
          </div>

          {!a.isCurrent && (
            <Alert variant="destructive" role="alert"><TriangleAlert />
              <AlertDescription>The record changed after this was written (a hold, a note, a file or a deadline). Do not rely on it: get a new assessment.</AlertDescription>
            </Alert>
          )}
          {a.source === 'Rules' && (
            <Alert variant="warning"><TriangleAlert />
              <AlertDescription>
                <p>{friendly(a.fallbackReason)}</p>
                {a.fallbackReason && <details className="mt-1 text-xs text-muted-foreground"><summary className="cursor-pointer">Technical detail</summary><p className="mt-1 break-all">{a.fallbackReason}</p></details>}
                <p className="mt-1">This basic summary flags notes that look open and obvious gaps. It cannot tell when a later note closed an earlier one, so read the note history.</p>
              </AlertDescription>
            </Alert>
          )}

          <p className="rounded-lg bg-card p-3 text-sm font-medium shadow-card">{a.result.overview}</p>
          <div className="grid gap-5 lg:grid-cols-3">
            <Findings title="Follow up" tone="text-warning-ink" items={a.result.followUps} empty="Nothing open found." />
            <Findings title="Conflicting information" tone="text-danger-ink" items={a.result.conflicts} empty="No conflicts found." />
            <Findings title="Unclear" tone="text-info-ink" items={a.result.unclear} empty="Nothing unclear." />
          </div>
          {a.droppedFindings > 0 && <p className="text-xs text-muted-foreground">{a.droppedFindings} finding(s) were removed because they cited nothing that exists on this application.</p>}
          {a.inputTokens != null && <p className="text-xs text-muted-foreground">{a.inputTokens} tokens in, {a.outputTokens} out.</p>}
        </div>
      )}
    </section>
  )
}
