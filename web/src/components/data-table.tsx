import {
  flexRender, getCoreRowModel, useReactTable, type ColumnDef, type VisibilityState,
} from '@tanstack/react-table'
import { ChevronLeft, ChevronRight, Columns3 } from 'lucide-react'
import { useEffect, useMemo, useState, type ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import {
  DropdownMenu, DropdownMenuCheckboxItem, DropdownMenuContent, DropdownMenuLabel, DropdownMenuSeparator, DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { PAGE_SIZES } from '@/lib/search'
import { cn } from '@/lib/utils'

declare module '@tanstack/react-table' {
  // eslint-disable-next-line @typescript-eslint/no-unused-vars
  interface ColumnMeta<TData, TValue> {
    /** Name shown in the Columns menu. Defaults to the header text. */
    label?: string
    /** Let the cell wrap onto several lines (tables default to one line). */
    wrap?: boolean
    /** Right-align numbers. */
    align?: 'right'
    /** Hide the column below this width, regardless of the Columns menu. */
    hideBelow?: 'md' | 'lg'
    /** Start hidden until staff turn it on. */
    defaultHidden?: boolean
  }
}

export interface Pagination {
  page: number; pageSize: number; total: number
  pageSizes?: readonly number[]
  onPage: (page: number) => void
  onPageSize: (size: number) => void
}

const HIDE_BELOW = { md: 'hidden md:table-cell', lg: 'hidden lg:table-cell' } as const

function useColumnVisibility<T>(columns: ColumnDef<T>[], storageKey: string) {
  const defaults = useMemo<VisibilityState>(
    () => Object.fromEntries(columns.map(c => [String(c.id), !c.meta?.defaultHidden])), [columns])
  const key = `applystart.columns.${storageKey}`
  const [visibility, setVisibility] = useState<VisibilityState>(() => {
    try { return { ...defaults, ...JSON.parse(localStorage.getItem(key) ?? '{}') } } catch { return defaults }
  })
  useEffect(() => { try { localStorage.setItem(key, JSON.stringify(visibility)) } catch { /* private mode: not remembered */ } }, [key, visibility])
  return { visibility, setVisibility, reset: () => setVisibility(defaults) }
}

/**
 * The one table for lists of records. Use it instead of a bare <Table> so every list behaves alike:
 *  - staff can show or hide columns, and the choice is remembered per `storageKey`;
 *  - a column with `enableHiding: false` is always shown (use it for the column that identifies the row);
 *  - rows can open a detail modal with `onRowClick` (mouse, or Enter/Space on a focused row);
 *  - paging is optional and server-side: pass `pagination` and fetch each page yourself.
 * Every column needs a stable `id`, and a `header` (or `meta.label`) staff will recognise.
 */
export default function DataTable<T>({
  columns, data, getRowId, storageKey, onRowClick, toolbar, empty, pagination, className,
}: {
  columns: ColumnDef<T>[]
  data: T[]
  getRowId: (row: T) => string
  storageKey: string
  onRowClick?: (row: T) => void
  /** Left of the Columns button: search box, filters. */
  toolbar?: ReactNode
  /** Shown inside the table when there are no rows. */
  empty?: ReactNode
  pagination?: Pagination
  className?: string
}) {
  const { visibility, setVisibility, reset } = useColumnVisibility(columns, storageKey)
  // TanStack Table v8 returns functions React Compiler cannot memoise, so it skips this component: a known limit of the library, not something to fix here.
  // oxlint-disable-next-line react/incompatible-library
  const table = useReactTable({
    data, columns, getRowId, state: { columnVisibility: visibility }, onColumnVisibilityChange: setVisibility, getCoreRowModel: getCoreRowModel(),
  })
  const hideable = table.getAllColumns().filter(c => c.getCanHide())
  const cellClass = (m: { wrap?: boolean; align?: 'right'; hideBelow?: 'md' | 'lg' } | undefined) =>
    cn(m?.wrap && 'whitespace-normal', m?.align === 'right' && 'text-right', m?.hideBelow && HIDE_BELOW[m.hideBelow])

  return (
    <div className={className}>
      <div className="mb-3 flex flex-wrap items-center justify-between gap-3">
        <div className="min-w-0 flex-1">{toolbar}</div>
        {hideable.length > 0 && (
          <DropdownMenu>
            <DropdownMenuTrigger asChild><Button variant="outline"><Columns3 />Columns</Button></DropdownMenuTrigger>
            <DropdownMenuContent align="end" className="w-52">
              <DropdownMenuLabel>Show columns</DropdownMenuLabel>
              <DropdownMenuSeparator />
              {hideable.map(c => (
                <DropdownMenuCheckboxItem key={c.id} checked={c.getIsVisible()} onCheckedChange={v => c.toggleVisibility(!!v)} onSelect={e => e.preventDefault()}>
                  {c.columnDef.meta?.label ?? String(c.columnDef.header)}
                </DropdownMenuCheckboxItem>
              ))}
              <DropdownMenuSeparator />
              <button type="button" className="w-full rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent" onClick={reset}>Reset to default</button>
            </DropdownMenuContent>
          </DropdownMenu>
        )}
      </div>

      <div className="overflow-hidden rounded-xl border bg-card shadow-card">
        <Table>
          <TableHeader>
            {table.getHeaderGroups().map(hg => (
              <TableRow key={hg.id} className="bg-muted/50 hover:bg-muted/50">
                {hg.headers.map(h => (
                  <TableHead key={h.id} className={cellClass(h.column.columnDef.meta)}>{flexRender(h.column.columnDef.header, h.getContext())}</TableHead>
                ))}
              </TableRow>
            ))}
          </TableHeader>
          <TableBody>
            {table.getRowModel().rows.map(r => (
              <TableRow key={r.id}
                className={onRowClick ? 'cursor-pointer focus-visible:bg-muted/60 focus-visible:outline-none' : undefined}
                {...(onRowClick && {
                  tabIndex: 0,
                  onClick: () => onRowClick(r.original),
                  // Keyboard users open a row with Enter or Space, unless the key was meant for a button or link inside it.
                  onKeyDown: (e: React.KeyboardEvent) => {
                    if ((e.key === 'Enter' || e.key === ' ') && e.target === e.currentTarget) { e.preventDefault(); onRowClick(r.original) }
                  },
                })}>
                {r.getVisibleCells().map(c => (
                  <TableCell key={c.id} className={cellClass(c.column.columnDef.meta)}>{flexRender(c.column.columnDef.cell, c.getContext())}</TableCell>
                ))}
              </TableRow>
            ))}
            {data.length === 0 && empty && (
              <TableRow><TableCell colSpan={table.getVisibleLeafColumns().length} className="py-10 text-center text-muted-foreground">{empty}</TableCell></TableRow>
            )}
          </TableBody>
        </Table>
        {pagination && <PageBar p={pagination} />}
      </div>
    </div>
  )
}

function PageBar({ p }: { p: Pagination }) {
  const pages = Math.max(1, Math.ceil(p.total / p.pageSize))
  const from = p.total === 0 ? 0 : (p.page - 1) * p.pageSize + 1
  const to = Math.min(p.total, p.page * p.pageSize)
  return (
    <div className="flex flex-wrap items-center justify-between gap-3 border-t px-4 py-3 text-sm">
      <span className="text-muted-foreground" aria-live="polite">Showing {from}–{to} of {p.total}</span>
      <div className="flex flex-wrap items-center gap-4">
        <label className="flex items-center gap-2 text-muted-foreground">Per page
          <Select value={String(p.pageSize)} onValueChange={v => p.onPageSize(Number(v))}>
            <SelectTrigger className="w-[4.5rem]" aria-label="Rows per page"><SelectValue /></SelectTrigger>
            <SelectContent>{(p.pageSizes ?? PAGE_SIZES).map(n => <SelectItem key={n} value={String(n)}>{n}</SelectItem>)}</SelectContent>
          </Select>
        </label>
        <nav className="flex items-center gap-2" aria-label="Pagination">
          <Button variant="outline" size="sm" disabled={p.page <= 1} onClick={() => p.onPage(p.page - 1)}><ChevronLeft />Previous</Button>
          <span className="tabular-nums text-muted-foreground">Page {p.page} of {pages}</span>
          <Button variant="outline" size="sm" disabled={p.page >= pages} onClick={() => p.onPage(p.page + 1)}>Next<ChevronRight /></Button>
        </nav>
      </div>
    </div>
  )
}
