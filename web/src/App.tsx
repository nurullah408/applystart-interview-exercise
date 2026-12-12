import { Navigate, Route, Routes, useLocation, useParams } from 'react-router-dom'
import AppSidebar from '@/components/AppSidebar'
import { DetailProvider } from '@/components/detail-context'
import { Separator } from '@/components/ui/separator'
import { SidebarInset, SidebarProvider, SidebarTrigger } from '@/components/ui/sidebar'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'
import ApplicationsPage from './pages/ApplicationsPage'
import ProgramsPage from './pages/ProgramsPage'
import ReportPage from './pages/ReportPage'

const SECTIONS: [string, string][] = [['/applications', 'Applications'], ['/programs', 'Programs'], ['/report', 'Report']]

function LegacyApplicationLink() {
  const { id = '' } = useParams()
  return <Navigate to={`/applications?application=${encodeURIComponent(id)}`} replace />
}

export default function App() {
  const { pathname } = useLocation()
  const section = SECTIONS.find(([p]) => pathname === p || pathname.startsWith(p + '/'))?.[1]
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
            <Routes>
              <Route path="/" element={<Navigate to="/applications" replace />} />
              <Route path="/applications" element={<ApplicationsPage />} />
              <Route path="/applications/:id" element={<LegacyApplicationLink />} />   {/* old page address: now opens the modal */}
              <Route path="/import" element={<Navigate to="/applications" replace />} />   {/* import now lives on the Applications page */}
              <Route path="/programs" element={<ProgramsPage />} />
              <Route path="/report" element={<ReportPage />} />
              <Route path="*" element={<p>Page not found.</p>} />
            </Routes>
          </main>
        </SidebarInset>
        <Toaster position="top-right" richColors={false} />
      </SidebarProvider>
      </DetailProvider>
    </TooltipProvider>
  )
}
