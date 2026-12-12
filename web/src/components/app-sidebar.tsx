import { LogOut } from 'lucide-react'
import { Link, useRouterState } from '@tanstack/react-router'
import { isActive, NAV, type NavItem } from '@/lib/nav'
import { useApplications } from '@/lib/queries'
import { useAuth } from '@/stores/auth'
import {
  Sidebar, SidebarContent, SidebarFooter, SidebarGroup, SidebarGroupContent, SidebarGroupLabel, SidebarHeader,
  SidebarMenu, SidebarMenuBadge, SidebarMenuButton, SidebarMenuItem, SidebarRail, useSidebar,
} from '@/components/ui/sidebar'

/** How many applications are not ready, so staff can see what needs attention from any page. Shares the applications query and re-renders only when the number changes. */
const useNotReadyCount = () => useApplications(all => all.filter(x => x.isReady === false).length).data ?? null

export default function AppSidebar() {
  const user = useAuth(s => s.user)
  const signOut = useAuth(s => s.signOut)
  const notReady = useNotReadyCount()
  const { isMobile, setOpenMobile } = useSidebar()
  const pathname = useRouterState({ select: r => r.location.pathname })
  const active = (to: string) => isActive(pathname, to)

  const item = ({ to, label, icon: Icon }: NavItem) => (
    <SidebarMenuItem key={to}>
      <SidebarMenuButton asChild isActive={active(to)} tooltip={label} size="default"
        className="relative data-[active=true]:font-medium data-[active=true]:before:absolute data-[active=true]:before:inset-y-2 data-[active=true]:before:left-0 data-[active=true]:before:w-[3px] data-[active=true]:before:rounded-full data-[active=true]:before:bg-brand">
        <Link to={to} onClick={() => isMobile && setOpenMobile(false)} aria-current={active(to) ? 'page' : undefined}>
          <Icon aria-hidden /><span>{label}</span>
        </Link>
      </SidebarMenuButton>
      {to === '/applications' && notReady !== null && notReady > 0 && (
        <SidebarMenuBadge className="bg-danger-soft text-danger-ink peer-data-[active=true]/menu-button:text-danger-ink" aria-label={`${notReady} not ready`}>{notReady}</SidebarMenuBadge>
      )}
    </SidebarMenuItem>
  )

  return (
    <Sidebar collapsible="icon" aria-label="Main navigation">
      <SidebarHeader className="p-2">
        <Link to="/" className="flex items-center gap-2.5 rounded-md p-0 text-sidebar-foreground no-underline hover:no-underline group-data-[collapsible=icon]:justify-center" aria-label="Applystart staff home">
          <span className="grid size-8 shrink-0 place-items-center rounded-lg bg-brand font-heading text-lg font-bold text-sidebar-primary-foreground" aria-hidden>A</span>
          <span className="min-w-0 group-data-[collapsible=icon]:hidden">
            <span className="block font-heading text-base font-medium leading-tight">Applystart</span>
            <span className="block text-xs text-sidebar-muted">Staff</span>
          </span>
        </Link>
      </SidebarHeader>
      <SidebarContent>
        <SidebarGroup className="group-data-[collapsible=icon]:pb-1">
          <SidebarGroupLabel className="text-sidebar-muted">Work</SidebarGroupLabel>
          <SidebarGroupContent><SidebarMenu>{NAV.work.map(item)}</SidebarMenu></SidebarGroupContent>
        </SidebarGroup>
        <SidebarGroup className="group-data-[collapsible=icon]:mt-1 group-data-[collapsible=icon]:border-t group-data-[collapsible=icon]:border-sidebar-border">
          <SidebarGroupLabel className="text-sidebar-muted">Data</SidebarGroupLabel>
          <SidebarGroupContent><SidebarMenu>{NAV.data.map(item)}</SidebarMenu></SidebarGroupContent>
        </SidebarGroup>
      </SidebarContent>
      <SidebarFooter className="gap-3 p-3 text-xs text-sidebar-muted">
        {user && (
          <SidebarMenu>
            <SidebarMenuItem>
              <SidebarMenuButton tooltip={`Sign out ${user.name}`} onClick={signOut} className="h-auto py-1.5">
                <LogOut aria-hidden />
                <span className="min-w-0 text-left"><span className="block truncate text-sm">{user.name}</span><span className="block text-xs text-sidebar-muted">Sign out</span></span>
              </SidebarMenuButton>
            </SidebarMenuItem>
          </SidebarMenu>
        )}
        <p className="group-data-[collapsible=icon]:hidden">Synthetic data only. The partner is a simulator.</p>
      </SidebarFooter>
      <SidebarRail />
    </Sidebar>
  )
}
