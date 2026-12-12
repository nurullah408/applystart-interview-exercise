import { createRootRoute } from '@tanstack/react-router'
import { modalSearch } from '@/lib/search'

// The root validates the modal params, so every page inherits ?application= and ?program= with types.
export const Route = createRootRoute({
  validateSearch: modalSearch,
  notFoundComponent: () => <p className="p-8">Page not found.</p>,
})
