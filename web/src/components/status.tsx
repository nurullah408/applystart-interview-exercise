import { AlertTriangle, CheckCircle2, CircleDashed, Clock, Hand, Loader2, XCircle } from 'lucide-react'
import type { SubmissionStatus } from '@/types'
import { Badge } from '@/components/ui/badge'
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip'

type Variant = 'success' | 'warning' | 'danger' | 'info' | 'muted'

/** Colour is never the only signal: every status has an icon and a word. */
export function ReadinessBadge({ ready, onHold }: { ready: boolean | null; onHold?: boolean }) {
  if (ready === null) return <Badge variant="muted"><CircleDashed />Not checked</Badge>
  return (
    <span className="inline-flex flex-wrap items-center gap-1.5">
      {ready ? <Badge variant="success"><CheckCircle2 />Ready</Badge> : <Badge variant="danger"><XCircle />Not ready</Badge>}
      {onHold && <Badge variant="warning"><Hand />On hold</Badge>}
    </span>
  )
}

const SUBMISSION: Record<SubmissionStatus, [string, Variant, typeof Clock]> = {
  NotSubmitted: ['Not sent', 'muted', CircleDashed],
  Submitting: ['Sending…', 'info', Loader2],
  Accepted: ['Accepted by partner', 'success', CheckCircle2],
  RejectedByPartner: ['Rejected by partner', 'danger', XCircle],
  Unconfirmed: ['No answer: unconfirmed', 'warning', Clock],
  Failed: ['Failed', 'danger', XCircle],
}

export function SubmissionBadge({ status }: { status: SubmissionStatus }) {
  const [label, variant, Icon] = SUBMISSION[status]
  return <Badge variant={variant}><Icon className={status === 'Submitting' ? 'animate-spin' : ''} />{label}</Badge>
}

export function DeadlineBadge({ source }: { source: 'Api' | 'ApiEstimated' | 'Sample' }) {
  if (source === 'Api') return <Badge variant="success"><CheckCircle2 />Confirmed</Badge>
  const why = source === 'Sample'
    ? 'Sample data, not a real deadline. Confirm before relying on it.'
    : 'Estimated from the nearest intake the data source lists. Confirm before relying on it.'
  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <Badge variant="warning" tabIndex={0}><AlertTriangle />{source === 'Sample' ? 'Sample, unconfirmed' : 'Estimated, unconfirmed'}</Badge>
      </TooltipTrigger>
      <TooltipContent>{why}</TooltipContent>
    </Tooltip>
  )
}
