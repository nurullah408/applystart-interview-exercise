import { create } from 'zustand'
import { createJSONStorage, persist } from 'zustand/middleware'

export interface User { name: string }

interface AuthState {
  user: User | null
  /** Sent as a Bearer token when present. In memory only: it is never written to storage, so a page reload signs a token user out. */
  token: string | null
  signIn: (user: User, token?: string | null) => void
  signOut: () => void
}

/**
 * Who is signed in. This holds only the session; server data lives in TanStack Query, never here.
 * The router reads `user` to guard routes, and the API wrapper reads `token` and calls `signOut` on a 401.
 * Only the user's name is kept (in sessionStorage, so it ends with the tab); the token is not.
 * When the API gets real sign-in with an HTTP-only cookie there is no token at all and this store keeps only `user`.
 */
export const useAuth = create<AuthState>()(
  persist(
    set => ({
      user: null,
      token: null,
      signIn: (user, token = null) => set({ user, token }),
      signOut: () => set({ user: null, token: null }),
    }),
    { name: 'applystart.session', storage: createJSONStorage(() => sessionStorage), partialize: s => ({ user: s.user }) },
  ),
)

/** Only follow a return address that stays inside this app. */
export const returnTo = (redirect?: string) => (redirect && redirect.startsWith('/') && !redirect.startsWith('//') ? redirect : '/applications')
