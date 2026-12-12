import { applicationsApi } from './applications'
import { importsApi } from './imports'
import { programsApi } from './programs'
import { reportApi } from './report'

// The whole API as one object, so callers write api.applications() and never build a URL themselves.
// To add an endpoint, add it to the resource file it belongs to (or a new file, spread in here).
export const api = { ...applicationsApi, ...importsApi, ...programsApi, ...reportApi }

export { ApiError } from './client'
export { PARTNER_MODES } from './applications'
