import type { ReactNode } from 'react'
import { ErrorAlert } from '@/components/feedback'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from '@/components/ui/dialog'
import { Skeleton } from '@/components/ui/skeleton'
import { cn } from '@/lib/utils'

const SIZE = { md: 'sm:max-w-2xl', lg: 'sm:max-w-5xl' } as const

/**
 * The one modal for showing the detail of a record. Use it instead of a page or a bare Dialog.
 *
 * - The header (title, badge, subtitle) is fixed; only the body scrolls.
 * - Loading and error states are handled here, so callers only render the loaded content.
 * - It is open for as long as it is mounted: mount it when there is something to show, call `onClose` to unmount.
 * - Keep line lengths readable inside it: use `max-w-prose` on running text.
 */
export default function DetailModal({
  title, badge, subtitle, size = 'md', loading, error, onClose, children,
}: {
  title: ReactNode
  /** Small identifier next to the title, such as a case number. */
  badge?: ReactNode
  subtitle?: ReactNode
  size?: keyof typeof SIZE
  loading?: boolean
  error?: string | null
  onClose: () => void
  children?: ReactNode
}) {
  return (
    <Dialog open onOpenChange={o => { if (!o) onClose() }}>
      <DialogContent className={cn('flex max-h-[90vh] flex-col gap-0 overflow-hidden bg-background p-0', SIZE[size])}>
        <DialogHeader className="shrink-0 gap-1 border-b px-7 pt-6 pb-4 text-left">
          <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1 pr-8">
            <DialogTitle className="text-2xl font-medium">{title}</DialogTitle>
            {badge}
          </div>
          <DialogDescription asChild><div className="text-sm text-muted-foreground">{subtitle}</div></DialogDescription>
        </DialogHeader>
        <div className="min-h-0 flex-1 overflow-y-auto px-7 py-6">
          {error && <ErrorAlert error={error} />}
          {loading && !error && <div className="space-y-3"><Skeleton className="h-8 w-1/2" /><Skeleton className="h-24 w-full" /><Skeleton className="h-32 w-full" /></div>}
          {!loading && !error && children}
        </div>
      </DialogContent>
    </Dialog>
  )
}

/** A titled block inside a DetailModal body, with the heading style every modal shares. */
export function ModalSection({ title, aside, children, className }: { title: string; aside?: ReactNode; children: ReactNode; className?: string }) {
  return (
    <section aria-label={title} className={cn('space-y-2', className)}>
      <div className="flex items-baseline justify-between gap-3">
        <h3 className="text-base font-medium">{title}</h3>
        {aside && <span className="text-sm text-muted-foreground">{aside}</span>}
      </div>
      {children}
    </section>
  )
}
