import { BarChart3, ClipboardList, GraduationCap } from 'lucide-react'
import { useEffect, useState } from 'react'
import { NavLink, useLocation } from 'react-router-dom'
import { api } from '@/api'
import {
  Sidebar, SidebarContent, SidebarFooter, SidebarGroup, SidebarGroupContent, SidebarGroupLabel, SidebarHeader,
  SidebarMenu, SidebarMenuBadge, SidebarMenuButton, SidebarMenuItem, SidebarRail, useSidebar,
} from '@/components/ui/sidebar'

const WORK = [
  { to: '/applications', label: 'Applications', icon: ClipboardList },
]
const DATA = [
  { to: '/programs', label: 'Programs', icon: GraduationCap },
  { to: '/report', label: 'Report', icon: BarChart3 },
]

/** How many applications are not ready, so staff can see what needs attention from any page. Refreshed on every navigation. */
function useNotReadyCount() {
  const { pathname } = useLocation()
  const [count, setCount] = useState<number | null>(null)
  useEffect(() => {
    let live = true
    api.applications().then(a => { if (live) setCount(a.filter(x => x.isReady === false).length) }).catch(() => { if (live) setCount(null) })
    return () => { live = false }
  }, [pathname])
  return count
}

export default function AppSidebar() {
  const notReady = useNotReadyCount()
  const { isMobile, setOpenMobile } = useSidebar()
  const { pathname } = useLocation()
  const active = (to: string) => pathname === to || pathname.startsWith(to + '/')

  const item = ({ to, label, icon: Icon }: typeof WORK[number]) => (
    <SidebarMenuItem key={to}>
      <SidebarMenuButton asChild isActive={active(to)} tooltip={label} size="default"
        className="relative data-[active=true]:font-medium data-[active=true]:before:absolute data-[active=true]:before:inset-y-2 data-[active=true]:before:left-0 data-[active=true]:before:w-[3px] data-[active=true]:before:rounded-full data-[active=true]:before:bg-brand">
        <NavLink to={to} onClick={() => isMobile && setOpenMobile(false)} aria-current={active(to) ? 'page' : undefined}>
          <Icon aria-hidden /><span>{label}</span>
        </NavLink>
      </SidebarMenuButton>
      {to === '/applications' && notReady !== null && notReady > 0 && (
        <SidebarMenuBadge className="bg-danger-soft text-danger-ink peer-data-[active=true]/menu-button:text-danger-ink" aria-label={`${notReady} not ready`}>{notReady}</SidebarMenuBadge>
      )}
    </SidebarMenuItem>
  )

  return (
    <Sidebar collapsible="icon" aria-label="Main navigation">
      <SidebarHeader className="p-2">
        <NavLink to="/" className="flex items-center gap-2.5 rounded-md p-0 text-sidebar-foreground no-underline hover:no-underline group-data-[collapsible=icon]:justify-center" aria-label="Applystart staff home">
          <span className="grid size-8 shrink-0 place-items-center rounded-lg bg-brand font-heading text-lg font-bold text-sidebar-primary-foreground" aria-hidden>A</span>
          <span className="min-w-0 group-data-[collapsible=icon]:hidden">
            <span className="block font-heading text-base font-medium leading-tight">Applystart</span>
            <span className="block text-xs text-sidebar-muted">Staff</span>
          </span>
        </NavLink>
      </SidebarHeader>
      <SidebarContent>
        <SidebarGroup className="group-data-[collapsible=icon]:pb-1">
          <SidebarGroupLabel className="text-sidebar-muted">Work</SidebarGroupLabel>
          <SidebarGroupContent><SidebarMenu>{WORK.map(item)}</SidebarMenu></SidebarGroupContent>
        </SidebarGroup>
        <SidebarGroup className="group-data-[collapsible=icon]:mt-1 group-data-[collapsible=icon]:border-t group-data-[collapsible=icon]:border-sidebar-border">
          <SidebarGroupLabel className="text-sidebar-muted">Data</SidebarGroupLabel>
          <SidebarGroupContent><SidebarMenu>{DATA.map(item)}</SidebarMenu></SidebarGroupContent>
        </SidebarGroup>
      </SidebarContent>
      <SidebarFooter className="p-3 text-xs text-sidebar-muted group-data-[collapsible=icon]:hidden">
        Synthetic data only. The partner is a simulator.
      </SidebarFooter>
      <SidebarRail />
    </Sidebar>
  )
}
