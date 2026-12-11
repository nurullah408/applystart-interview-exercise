import { BarChart3, ClipboardList, GraduationCap, Upload } from 'lucide-react'
import { NavLink, Navigate, Route, Routes } from 'react-router-dom'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'
import { cn } from '@/lib/utils'
import ApplicationDetailPage from './pages/ApplicationDetailPage'
import ApplicationsPage from './pages/ApplicationsPage'
import ImportPage from './pages/ImportPage'
import ProgramsPage from './pages/ProgramsPage'
import ReportPage from './pages/ReportPage'

const NAV = [
  { to: '/applications', label: 'Applications', icon: ClipboardList },
  { to: '/import', label: 'Import', icon: Upload },
  { to: '/programs', label: 'Programs', icon: GraduationCap },
  { to: '/report', label: 'Report', icon: BarChart3 },
]

export default function App() {
  return (
    <TooltipProvider delayDuration={150}>
      <header className="sticky top-0 z-30 bg-topbar text-topbar-foreground shadow-raised">
        <div className="mx-auto flex h-14 max-w-6xl items-center gap-8 px-4 sm:px-6">
          <NavLink to="/" className="flex items-center gap-2.5 text-topbar-foreground no-underline hover:no-underline">
            <span className="grid size-8 place-items-center rounded-lg bg-brand font-heading text-lg font-bold text-topbar" aria-hidden>A</span>
            <span className="font-heading text-lg font-medium">Applystart</span>
            <span className="hidden rounded bg-white/10 px-1.5 py-0.5 text-xs text-topbar-muted sm:inline">Staff</span>
          </NavLink>
          <nav aria-label="Main" className="flex h-full items-stretch gap-1">
            {NAV.map(({ to, label, icon: Icon }) => (
              <NavLink key={to} to={to} className={({ isActive }) => cn(
                'relative flex items-center gap-2 px-3 text-sm no-underline transition-colors hover:no-underline',
                isActive ? 'text-topbar-foreground after:absolute after:inset-x-3 after:bottom-0 after:h-0.5 after:rounded-full after:bg-brand'
                         : 'text-topbar-muted hover:text-topbar-foreground')}>
                <Icon className="size-4" aria-hidden /><span className="hidden sm:inline">{label}</span><span className="sm:hidden sr-only">{label}</span>
              </NavLink>
            ))}
          </nav>
        </div>
      </header>
      <main className="mx-auto max-w-6xl px-4 py-8 pb-24 sm:px-6">
        <Routes>
          <Route path="/" element={<Navigate to="/applications" replace />} />
          <Route path="/applications" element={<ApplicationsPage />} />
          <Route path="/applications/:id" element={<ApplicationDetailPage />} />
          <Route path="/import" element={<ImportPage />} />
          <Route path="/programs" element={<ProgramsPage />} />
          <Route path="/report" element={<ReportPage />} />
          <Route path="*" element={<p>Page not found.</p>} />
        </Routes>
      </main>
      <Toaster position="top-right" richColors={false} />
    </TooltipProvider>
  )
}
