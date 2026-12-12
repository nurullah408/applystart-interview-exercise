import { Hand, HandMetal } from 'lucide-react'
import { useState } from 'react'
import { toast } from 'sonner'
import type { ApplicationDetail } from '@/types'
import { ErrorAlert } from '@/components/feedback'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Textarea } from '@/components/ui/textarea'
import { fmtDateTime } from '@/lib/format'
import { errorText, useClearHold, useSetHold } from '@/lib/queries'
import { initialsOf } from '@/lib/format'
import { useAuth } from '@/stores/auth'

export default function HoldPanel({ app }: { app: ApplicationDetail }) {
  const [reason, setReason] = useState('')
  const user = useAuth(s => s.user)
  const [by, setBy] = useState(() => (user ? initialsOf(user.name) : ''))   // whoever is signed in, still editable
  const [open, setOpen] = useState(false)
  const setHold = useSetHold(app.id)
  const clearHold = useClearHold(app.id)
  const busy = setHold.isPending || clearHold.isPending
  const error = errorText(setHold.error ?? clearHold.error)
  const locked = app.submissionStatus === 'Submitting' || app.submissionStatus === 'Accepted'

  const done = (msg: string) => () => { setReason(''); setOpen(false); toast.success(msg) }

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
            <Button variant="outline" disabled={busy} onClick={() => clearHold.mutate(undefined, { onSuccess: done('Hold removed') })}><HandMetal />Remove hold</Button>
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
              <Button disabled={busy || locked || !reason.trim()} onClick={() => setHold.mutate({ reason: reason.trim(), setBy: by.trim() }, { onSuccess: done('Placed on hold') })}><Hand />Place on hold</Button>
              <Button variant="ghost" onClick={() => { setOpen(false); setReason('') }}>Cancel</Button>
            </div>
          </>
        )}
        <ErrorAlert error={error} />
      </CardContent>
    </Card>
  )
}
