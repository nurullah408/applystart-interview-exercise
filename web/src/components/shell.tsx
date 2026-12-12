import { Outlet, useRouterState } from '@tanstack/react-router'
import AppSidebar from '@/components/app-sidebar'
import { DetailProvider } from '@/components/detail-context'
import { sectionName } from '@/lib/nav'
import { Separator } from '@/components/ui/separator'
import { SidebarInset, SidebarProvider, SidebarTrigger } from '@/components/ui/sidebar'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'

/** The signed-in layout: sidebar, top bar, the page, and the detail modals that open on top of any page. */
export default function Shell() {
  const pathname = useRouterState({ select: s => s.location.pathname })
  const section = sectionName(pathname)
  return (
    <TooltipProvider delayDuration={150}>
      <DetailProvider>
        <SidebarProvider>
          <AppSidebar />
          <SidebarInset className="bg-background">
            <header className="sticky top-0 z-20 flex h-12 items-center gap-2 border-b bg-background/90 px-4 backdrop-blur">
              <SidebarTrigger aria-label="Toggle sidebar" />
              <Separator orientation="vertical" className="h-5" />
              <span className="text-sm text-muted-foreground">{section ?? 'Applystart staff'}</span>
            </header>
            <main className="mx-auto w-full max-w-6xl px-4 py-8 pb-24 sm:px-6">
              <Outlet />
            </main>
          </SidebarInset>
          <Toaster position="top-right" richColors={false} />
        </SidebarProvider>
      </DetailProvider>
    </TooltipProvider>
  )
}
