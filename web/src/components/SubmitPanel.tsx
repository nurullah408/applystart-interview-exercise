import { Send } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { api, ApiError, PARTNER_MODES, type ApplicationDetail } from '@/api'
import { ErrorAlert } from '@/components/feedback'
import { SubmissionBadge } from '@/components/status'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Label } from '@/components/ui/label'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { fmtDateTime } from '@/lib/format'
import { messageOf, useLoad } from '@/lib/use-load'

const OUTCOME = { Accepted: ['success', 'Accepted'], Rejected: ['danger', 'Rejected'], TimedOut: ['warning', 'No answer'], Error: ['danger', 'Error'] } as const

export default function SubmitPanel({ app, onChanged }: { app: ApplicationDetail; onChanged: () => void }) {
  const history = useLoad(() => api.submissions(app.id), [app.id, app.submissionStatus])
  const [mode, setMode] = useState('normal')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [blockers, setBlockers] = useState<{ id: string; message: string | null }[]>([])

  const s = app.submissionStatus
  const accepted = s === 'Accepted'
  const interrupted = s === 'Submitting' && !busy       // stuck from an earlier session: the server allows recovery once it is stale
  const blockedBy = !app.readiness.isReady ? (app.hold.onHold ? 'It is on hold.' : 'It is not ready.') : null
  const label = interrupted ? 'Send may have been interrupted: retry'
    : s === 'Unconfirmed' || s === 'Failed' ? 'Retry (same request key)' : s === 'RejectedByPartner' ? 'Send again (new request)' : 'Send to partner'

  async function send() {
    setBusy(true); setError(null); setBlockers([])
    try {
      const r = (await api.submit(app.id, mode === 'normal' ? null : mode)).submission
      const msg = `Attempt ${r.attempt}: ${r.outcome ?? 'no outcome'}${r.partnerReference ? `, reference ${r.partnerReference}` : ''}`
      if (r.outcome === 'Accepted') toast.success('Sent and accepted', { description: msg })
      else if (r.outcome === 'TimedOut') toast.warning('No answer from the partner', { description: 'It may or may not have arrived. A retry reuses the same request key.' })
      else toast.error('Not accepted', { description: msg })
    } catch (e) { setError(messageOf(e)); if (e instanceof ApiError) setBlockers(e.blockers) }
    finally { setBusy(false); onChanged(); void history.reload() }
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><Send className="size-4" aria-hidden />Send to partner</CardTitle>
        <CardDescription className="flex items-center gap-2">Status <SubmissionBadge status={s} /></CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        {s === 'Unconfirmed' && <Alert variant="warning"><AlertDescription>The partner did not answer in time, so we do not know if it arrived. Retrying sends the <b>same request key</b>, so the partner will not process it twice. Check with the partner first if it is urgent.</AlertDescription></Alert>}
        {s === 'RejectedByPartner' && <Alert variant="warning"><AlertDescription>The partner rejected it. Fix the problem first; sending again creates a new request.</AlertDescription></Alert>}
        {interrupted && <Alert variant="warning"><AlertDescription>This shows as sending. If it is genuinely still in progress the server will refuse a second send; if it was interrupted, retry reuses the same request key.</AlertDescription></Alert>}

        <Button className="w-full" onClick={send} disabled={busy || accepted || !app.readiness.isReady}>
          <Send />{busy ? 'Sending… (can take several seconds)' : accepted ? 'Already accepted' : label}
        </Button>
        {blockedBy && !accepted && <p className="text-sm text-muted-foreground">Cannot send: {blockedBy} The reasons are in the box at the top.</p>}

        <details className="group text-sm">
          <summary className="cursor-pointer text-xs text-muted-foreground hover:text-foreground">Demo only: choose how the partner simulator behaves</summary>
          <div className="mt-2 rounded-lg border border-dashed p-3">
            <Label htmlFor="partner-mode" className="text-xs text-muted-foreground">Partner behaviour</Label>
            <Select value={mode} onValueChange={setMode} disabled={busy}>
              <SelectTrigger id="partner-mode" className="mt-1.5 w-full" aria-label="Simulated partner mode"><SelectValue /></SelectTrigger>
              <SelectContent>
                <SelectItem value="normal">Normal (accepts)</SelectItem>
                {PARTNER_MODES.filter(m => m !== 'accept').map(m => <SelectItem key={m} value={m}>{m}</SelectItem>)}
              </SelectContent>
            </Select>
            <p className="mt-1.5 text-xs text-muted-foreground">A real partner has no such option.</p>
          </div>
        </details>
        <ErrorAlert error={error} blockers={blockers} title="Not sent" />

        <div>
          <h3 className="mb-1.5 text-sm font-medium">History</h3>
          {history.data && history.data.length === 0 && <p className="text-sm text-muted-foreground">Not sent yet.</p>}
          {history.data && history.data.length > 0 && (
            <Table>
              <TableHeader><TableRow><TableHead>#</TableHead><TableHead>Outcome</TableHead><TableHead>Reference</TableHead><TableHead>Key</TableHead></TableRow></TableHeader>
              <TableBody>
                {history.data.map(h => (
                  <TableRow key={h.id}>
                    <TableCell>{h.attempt}</TableCell>
                    <TableCell className="whitespace-normal">
                      {h.outcome ? <Badge variant={OUTCOME[h.outcome][0]}>{OUTCOME[h.outcome][1]}{h.httpStatus ? ` (${h.httpStatus})` : ''}</Badge> : <Badge variant="info">In flight</Badge>}
                      <div className="mt-0.5 text-xs text-muted-foreground">{fmtDateTime(h.sentAt)}</div>
                      {h.detail && <div className="text-xs text-muted-foreground">{h.detail}</div>}
                    </TableCell>
                    <TableCell className="font-mono text-xs">{h.partnerReference ?? '—'}</TableCell>
                    <TableCell className="font-mono text-xs" title={h.idempotencyKey}>{h.idempotencyKey.slice(0, 8)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </div>
      </CardContent>
    </Card>
  )
}
