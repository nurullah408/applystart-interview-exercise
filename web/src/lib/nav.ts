import { BarChart3, ClipboardList, GraduationCap } from 'lucide-react'

/** The main navigation, in one place: the sidebar draws it and the top bar names the current section from it. */
export const NAV = {
  work: [{ to: '/applications', label: 'Applications', icon: ClipboardList }],
  data: [{ to: '/programs', label: 'Programs', icon: GraduationCap }, { to: '/report', label: 'Report', icon: BarChart3 }],
} as const

export type NavItem = (typeof NAV)['work' | 'data'][number]

export const isActive = (pathname: string, to: string) => pathname === to || pathname.startsWith(to + '/')
export const sectionName = (pathname: string) => [...NAV.work, ...NAV.data].find(i => isActive(pathname, i.to))?.label
