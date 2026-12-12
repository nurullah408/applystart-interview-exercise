import { Hand, HandMetal } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import { api, type ApplicationDetail } from '@/api'
import { ErrorAlert } from '@/components/feedback'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Textarea } from '@/components/ui/textarea'
import { fmtDateTime } from '@/lib/format'
import { messageOf } from '@/lib/use-load'

export default function HoldPanel({ app, onChanged }: { app: ApplicationDetail; onChanged: () => void }) {
  const [reason, setReason] = useState('')
  const [by, setBy] = useState('')
  const [open, setOpen] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const locked = app.submissionStatus === 'Submitting' || app.submissionStatus === 'Accepted'

  async function act(fn: () => Promise<unknown>, done: string) {
    setBusy(true); setError(null)
    try { await fn(); setReason(''); setOpen(false); toast.success(done); onChanged() } catch (e) { setError(messageOf(e)) } finally { setBusy(false) }
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2"><Hand className="size-4 text-warning-ink" aria-hidden />Hold</CardTitle>
        <CardDescription>{app.hold.onHold ? 'Blocks sending until removed.' : 'Stops this going out, for example while the student decides whether to defer. Notes alone never block sending; a hold does.'}</CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        {app.hold.onHold ? (
          <>
            <p><Badge variant="warning"><Hand />On hold</Badge></p>
            <p className="font-medium">{app.hold.reason}</p>
            <p className="text-xs text-muted-foreground">Set by {app.hold.setBy ?? 'unknown'} on {fmtDateTime(app.hold.setAt)}. While on hold the application is not ready.</p>
            <Button variant="outline" disabled={busy} onClick={() => act(() => api.clearHold(app.id), 'Hold removed')}><HandMetal />Remove hold</Button>
          </>
        ) : !open ? (
          <Button variant="outline" disabled={locked} onClick={() => setOpen(true)}><Hand />Place on hold…</Button>
        ) : (
          <>
            <div className="space-y-1.5"><Label htmlFor="hold-reason">Reason (required)</Label>
              <Textarea id="hold-reason" autoFocus value={reason} maxLength={500} onChange={e => setReason(e.target.value)} disabled={locked} placeholder="Why should this wait?" /></div>
            <div className="space-y-1.5"><Label htmlFor="hold-by">Your initials</Label>
              <Input id="hold-by" value={by} maxLength={20} onChange={e => setBy(e.target.value)} disabled={locked} className="max-w-32" /></div>
            <div className="flex gap-2">
              <Button disabled={busy || locked || !reason.trim()} onClick={() => act(() => api.setHold(app.id, reason.trim(), by.trim()), 'Placed on hold')}><Hand />Place on hold</Button>
              <Button variant="ghost" onClick={() => { setOpen(false); setReason('') }}>Cancel</Button>
            </div>
          </>
        )}
        <ErrorAlert error={error} />
      </CardContent>
    </Card>
  )
}
