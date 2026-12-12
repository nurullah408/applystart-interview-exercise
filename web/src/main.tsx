import { QueryClientProvider } from '@tanstack/react-query'
import { createRouter, RouterProvider } from '@tanstack/react-router'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { queryClient } from './lib/queries'
import { routeTree } from './routeTree.gen'   // generated from the files in src/routes by the TanStack Router Vite plugin
import { useAuth } from './stores/auth'
import './styles/index.css'

const router = createRouter({ routeTree, defaultPreload: 'intent' })

// Signing out, by the user or after a 401, drops every cached record (the next person must not see them) and re-runs the guard.
useAuth.subscribe((state, prev) => {
  if (prev.user && !state.user) { queryClient.clear(); void router.invalidate() }
})

declare module '@tanstack/react-router' {
  interface Register { router: typeof router }
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  </StrictMode>,
)
