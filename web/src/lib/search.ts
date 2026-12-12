/** Typed search params. Every value is optional, so a link with none of them is valid and an unknown or malformed value is simply dropped. */
export const FILTER_KEYS = ['ready', 'notready', 'hold', 'attention'] as const
export type Filter = 'all' | (typeof FILTER_KEYS)[number]
export const PAGE_SIZES = [5, 10, 25, 50] as const
const REPORT_TABS = ['programs', 'applicants'] as const

// The router parses "123" as a number, so anything that should be text is converted back.
const text = (v: unknown): string | undefined => (typeof v === 'string' && v ? v : typeof v === 'number' ? String(v) : undefined)
const oneOf = <T extends string | number>(list: readonly T[], v: unknown): T | undefined => list.find(x => x === v || String(x) === String(v))
const positiveInt = (v: unknown): number | undefined => { const n = Number(v); return Number.isInteger(n) && n > 0 ? n : undefined }

export interface ModalSearch { application?: string; program?: string }
export const modalSearch = (s: Record<string, unknown>): ModalSearch => ({ application: text(s.application), program: text(s.program) })

export interface ApplicationsSearch { filter?: Exclude<Filter, 'all'>; q?: string }
export const applicationsSearch = (s: Record<string, unknown>): ApplicationsSearch => ({ filter: oneOf(FILTER_KEYS, s.filter), q: text(s.q) })

export interface ProgramsSearch { q?: string; page?: number; size?: (typeof PAGE_SIZES)[number] }
export const programsSearch = (s: Record<string, unknown>): ProgramsSearch => ({ q: text(s.q), page: positiveInt(s.page), size: oneOf(PAGE_SIZES, s.size) })

export interface ReportSearch { tab?: (typeof REPORT_TABS)[number] }
export const reportSearch = (s: Record<string, unknown>): ReportSearch => ({ tab: oneOf(REPORT_TABS, s.tab) })

export interface SignInSearch { redirect?: string }
export const signInSearch = (s: Record<string, unknown>): SignInSearch => ({ redirect: text(s.redirect) })
