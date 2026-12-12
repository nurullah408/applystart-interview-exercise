import { ArrowRight, CheckCircle2, FileQuestion, FileX2, GitMerge, MessageSquareOff, ShieldAlert } from 'lucide-react'
import type { ReactNode } from 'react'
import { useDetail } from '@/components/detail-context'
import type { ImportIssue } from '@/api'
import { Badge } from '@/components/ui/badge'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { fmtLegacyTime } from '@/lib/format'

type Tone = 'danger' | 'warning' | 'info' | 'muted'

interface Group { key: string; title: string; meaning: string; tone: Tone; icon: typeof ShieldAlert; kinds: string[] }

// Ordered by how much a person needs to act: what was NOT imported first, what was handled automatically last.
const GROUPS: Group[] = [
  { key: 'rejected', title: 'Not imported', tone: 'danger', icon: FileX2, kinds: ['Rejected'],
    meaning: 'These rows were left out because the system could not safely place them. Someone needs to decide who or what they are.' },
  { key: 'unresolved', title: 'Imported, but blocked', tone: 'warning', icon: ShieldAlert, kinds: ['Unresolved'],
    meaning: 'The application was imported but cannot be sent until the data is fixed in the spreadsheet and imported again.' },
  { key: 'orphans', title: 'Not attached to any application', tone: 'warning', icon: MessageSquareOff, kinds: ['OrphanNote', 'OrphanFile'],
    meaning: 'Notes and files that point at an application that does not exist or was not imported. Nothing was guessed.' },
  { key: 'merged', title: 'Duplicates merged automatically', tone: 'muted', icon: GitMerge, kinds: ['Merged'],
    meaning: 'Done for you. Look only if a combined record seems wrong.' },
]

const KIND_LABEL: Record<string, string> = { Rejected: 'Not imported', Unresolved: 'Blocked', OrphanNote: 'Orphan note', OrphanFile: 'Orphan file', Merged: 'Merged' }

function Who({ i }: { i: ImportIssue }) {
  const { openApplication } = useDetail()
  if (i.applicantName || i.applicantEmail) {
    const name = i.applicantName ?? 'No name'
    return (
      <div className="min-w-0">
        <div className="font-medium">
          {i.applicationId ? <button type="button" className="text-link underline-offset-2 hover:underline" onClick={() => openApplication(i.applicationId!)}>{name}</button> : name}
          {i.caseRef && <Badge variant="outline" className="ml-2 font-mono">{i.caseRef}</Badge>}
        </div>
        <div className="truncate text-sm text-muted-foreground">{i.applicantEmail ?? 'no email'}{i.program ? ` · ${i.program}` : ''}</div>
      </div>
    )
  }
  return null
}

function Quote({ children }: { children: ReactNode }) {
  return <blockquote className="mt-1 border-l-2 border-border pl-3 text-sm italic text-foreground/80">{children}</blockquote>
}

/** What the spreadsheet said, for records that were never imported and so have no application page to open. */
function SourceDetail({ i }: { i: ImportIssue }) {
  const s = i.source
  if (!s) return <p className="text-sm text-muted-foreground">Detail was not recorded for this run. Import again to see it.</p>

  if (i.kind === 'OrphanNote' || s.noteText) {
    return (
      <div>
        <div className="flex flex-wrap items-center gap-2 text-sm">
          <Badge variant="outline" className="font-mono">{i.subjectRef}</Badge>
          <span className="text-muted-foreground">written {fmtLegacyTime(s.loggedAt ? `${s.loggedAt.replace(' ', 'T')}:00Z` : null)} by {s.initials ?? '?'}</span>
          {s.claimedCaseRef && <span>says it belongs to <Badge variant="outline" className="font-mono">{s.claimedCaseRef}</Badge></span>}
        </div>
        {s.noteText && <Quote>{s.noteText}</Quote>}
      </div>
    )
  }
  if (i.kind === 'OrphanFile') {
    return (
      <p className="text-sm">
        <span className="font-mono">{i.subjectRef}</span>
        {s.claimedCaseRef ? <> is listed on the spreadsheet row for <Badge variant="outline" className="font-mono">{s.claimedCaseRef}</Badge>, which was not imported.</> : ' is in the files folder but no row lists it.'}
      </p>
    )
  }
  // a tracker row
  const none = (v?: string) => v ?? <span className="text-muted-foreground">(blank)</span>
  return (
    <dl className="grid grid-cols-[6rem_1fr] gap-x-3 gap-y-0.5 text-sm">
      <dt className="text-muted-foreground">Case</dt><dd className="font-mono">{none(s.caseRef)}</dd>
      <dt className="text-muted-foreground">Student</dt><dd>{none(s.name)} · {none(s.email)} · <span className="font-mono">{none(s.studentRef)}</span></dd>
      <dt className="text-muted-foreground">Program typed</dt><dd>{none(s.programText)}</dd>
      <dt className="text-muted-foreground">Files listed</dt><dd>{none(s.documents)}</dd>
    </dl>
  )
}

function IssueItem({ i }: { i: ImportIssue }) {
  const known = i.applicantName || i.applicantEmail
  return (
    <li className="space-y-2 py-4 first:pt-0 last:pb-0">
      <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-1">
        <div className="min-w-0">
          {known ? <Who i={i} /> : (
            <div className="font-medium">
              {i.kind === 'OrphanNote' ? 'A note with no application' : i.kind === 'OrphanFile' ? 'A file with no application' : 'A spreadsheet row we could not place'}
              {i.subjectRef && <Badge variant="outline" className="ml-2 font-mono">{i.subjectRef}</Badge>}
            </div>
          )}
        </div>
        <Badge variant={i.kind === 'Merged' ? 'muted' : i.kind === 'Rejected' ? 'danger' : 'warning'}>{KIND_LABEL[i.kind] ?? i.kind}</Badge>
      </div>

      <p className="text-sm">{i.reason}</p>
      {!known && <div className="rounded-lg bg-muted/60 p-3"><SourceDetail i={i} /></div>}
      {known && i.source?.programText && i.kind === 'Unresolved' && !i.program && (
        <p className="text-sm text-muted-foreground">Program as typed in the sheet: <b className="text-foreground">{i.source.programText}</b></p>
      )}
      <p className="flex items-start gap-1.5 text-sm font-medium text-foreground"><ArrowRight className="mt-0.5 size-4 shrink-0 text-brand" aria-hidden />{i.nextStep}</p>
      <p className="text-xs text-muted-foreground">Spreadsheet: {i.sheet === 'files' ? 'files folder' : `${i.sheet}, row ${i.row}`}</p>
    </li>
  )
}

export default function IssueGroups({ issues }: { issues: ImportIssue[] }) {
  if (issues.length === 0) {
    return <Card><CardContent className="flex items-center gap-2 pt-6 text-sm"><CheckCircle2 className="size-4 text-success-ink" aria-hidden />Nothing needs a person.</CardContent></Card>
  }
  return (
    <div className="space-y-5">
      {GROUPS.map(g => {
        const items = issues.filter(i => g.kinds.includes(i.kind))
        if (items.length === 0) return null
        return (
          <Card key={g.key} className={g.tone === 'muted' ? 'bg-muted/30' : undefined}>
            <CardHeader>
              <CardTitle className="flex items-center gap-2"><g.icon className="size-4" aria-hidden />{g.title}<Badge variant={g.tone}>{items.length}</Badge></CardTitle>
              <CardDescription>{g.meaning}</CardDescription>
            </CardHeader>
            <CardContent><ul className="divide-y">{items.map((i, n) => <IssueItem key={`${i.sheet}-${i.row}-${n}`} i={i} />)}</ul></CardContent>
          </Card>
        )
      })}
      {issues.some(i => !GROUPS.some(g => g.kinds.includes(i.kind))) && (
        <Card><CardHeader><CardTitle className="flex items-center gap-2"><FileQuestion className="size-4" />Other</CardTitle></CardHeader>
          <CardContent><ul className="divide-y">{issues.filter(i => !GROUPS.some(g => g.kinds.includes(i.kind))).map((i, n) => <IssueItem key={n} i={i} />)}</ul></CardContent></Card>
      )}
    </div>
  )
}
