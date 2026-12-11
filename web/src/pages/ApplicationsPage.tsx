import { ClipboardList, Hand, Search, ShieldAlert, ShieldCheck, ShieldX, Send } from 'lucide-react'
import { useMemo, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api, type ApplicationListItem } from '@/api'
import { EmptyState, ErrorAlert, PageHeader, TableSkeleton } from '@/components/feedback'
import { ReadinessBadge, SubmissionBadge } from '@/components/status'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Input } from '@/components/ui/input'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { useLoad } from '@/lib/use-load'
import { cn } from '@/lib/utils'

type Filter = 'all' | 'ready' | 'notready' | 'hold' | 'attention'
const attention = (a: ApplicationListItem) => ['Unconfirmed', 'Failed', 'RejectedByPartner'].includes(a.submissionStatus)
const FILTERS: { key: Filter; label: string; icon: typeof Send; tone: string; test: (a: ApplicationListItem) => boolean }[] = [
  { key: 'all', label: 'All applications', icon: ClipboardList, tone: 'text-foreground', test: () => true },
  { key: 'ready', label: 'Ready to send', icon: ShieldCheck, tone: 'text-success-ink', test: a => a.isReady === true },
  { key: 'notready', label: 'Not ready', icon: ShieldX, tone: 'text-danger-ink', test: a => a.isReady === false },
  { key: 'hold', label: 'On hold', icon: Hand, tone: 'text-warning-ink', test: a => a.onHold },
  { key: 'attention', label: 'Partner needs attention', icon: ShieldAlert, tone: 'text-warning-ink', test: attention },
]

export default function ApplicationsPage() {
  const { data, error, loading } = useLoad(() => api.applications())
  const [filter, setFilter] = useState<Filter>('all')
  const [q, setQ] = useState('')
  const navigate = useNavigate()

  const rows = useMemo(() => {
    const test = FILTERS.find(f => f.key === filter)!.test
    const t = q.trim().toLowerCase()
    return (data ?? []).filter(test).filter(a => !t || [a.caseRef, a.applicantName, a.program, a.studentRef].some(v => v?.toLowerCase().includes(t)))
  }, [data, filter, q])

  return (
    <>
      <PageHeader title="Applications" description="Every student application and whether it can go to the partner. Select a card to filter the list." />
      <ErrorAlert error={error} />

      {loading && !data && <TableSkeleton />}
      {data && data.length === 0 && (
        <EmptyState icon={ClipboardList} title="No applications yet">
          Import the legacy export to get started. <Link to="/import" className="font-medium">Go to Import</Link>
        </EmptyState>
      )}

      {data && data.length > 0 && (
        <>
          <div className="mb-5 grid grid-cols-2 gap-3 md:grid-cols-5" role="group" aria-label="Filter applications">
            {FILTERS.map(f => (
              <button key={f.key} type="button" onClick={() => setFilter(f.key)} aria-pressed={filter === f.key}
                className={cn('rounded-xl border bg-card p-3.5 text-left shadow-card transition hover:shadow-raised',
                  filter === f.key ? 'border-brand ring-2 ring-brand/30' : 'border-border')}>
                <span className={cn('flex items-center gap-1.5 text-xs font-medium', f.tone)}><f.icon className="size-4" aria-hidden />{f.label}</span>
                <span className="mt-1 block font-heading text-3xl font-medium text-foreground">{data.filter(f.test).length}</span>
              </button>
            ))}
          </div>

          <div className="relative mb-4 max-w-sm">
            <Search className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden />
            <Input className="pl-9" placeholder="Search case, student or program" value={q} onChange={e => setQ(e.target.value)} aria-label="Search applications" />
          </div>

          <div className="overflow-hidden rounded-xl border bg-card shadow-card">
            <Table>
              <TableHeader>
                <TableRow className="bg-muted/50 hover:bg-muted/50">
                  <TableHead>Case</TableHead><TableHead>Student</TableHead><TableHead>Program</TableHead>
                  <TableHead>Readiness</TableHead><TableHead className="hidden lg:table-cell">Files</TableHead><TableHead>Partner</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {rows.map(a => (
                  <TableRow key={a.id} className="cursor-pointer" onClick={() => void navigate(`/applications/${a.id}`)}>
                    <TableCell className="font-mono text-sm font-medium"><Link to={`/applications/${a.id}`} onClick={e => e.stopPropagation()}>{a.caseRef}</Link></TableCell>
                    <TableCell>
                      <div className="font-medium">{a.applicantName ?? <span className="text-muted-foreground">No name</span>}</div>
                      <div className="font-mono text-xs text-muted-foreground">{a.studentRef}</div>
                    </TableCell>
                    <TableCell>{a.program ?? <Badge variant="warning">Not resolved</Badge>}</TableCell>
                    <TableCell className="whitespace-normal">
                      <ReadinessBadge ready={a.isReady} onHold={a.onHold} />
                      {a.blockers.length > 0 && (
                        <p className="mt-1 text-xs text-muted-foreground">
                          {a.blockers.slice(0, 2).map(b => b.title).join(' · ')}{a.blockers.length > 2 ? ` · +${a.blockers.length - 2} more` : ''}
                        </p>
                      )}
                    </TableCell>
                    <TableCell className="hidden text-sm text-muted-foreground lg:table-cell">
                      {a.filesPresent}/{a.fileCount} files · {a.noteCount} note{a.noteCount === 1 ? '' : 's'}
                    </TableCell>
                    <TableCell><SubmissionBadge status={a.submissionStatus} /></TableCell>
                  </TableRow>
                ))}
                {rows.length === 0 && (
                  <TableRow><TableCell colSpan={6} className="py-10 text-center text-muted-foreground">
                    Nothing matches. <Button variant="link" className="h-auto p-0" onClick={() => { setFilter('all'); setQ('') }}>Clear filters</Button>
                  </TableCell></TableRow>
                )}
              </TableBody>
            </Table>
          </div>
        </>
      )}
    </>
  )
}
