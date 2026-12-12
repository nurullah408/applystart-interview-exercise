import { useEffect, useRef, useState } from 'react'

/**
 * A search box whose value lives in the address. Typing updates the box at once; the address (and so any request that
 * depends on it) follows after a short pause. Back and Forward put the box back in step with the address.
 * Use it for every search field so a searched view can always be linked to.
 */
export function useSearchBox(urlValue: string, commit: (value: string) => void, delayMs = 300) {
  const [text, setText] = useState(urlValue)

  // The address changed from outside (Back, Forward, a link): show it in the box. Done while rendering, as React advises
  // for state that follows a prop, so there is no extra render pass and no effect.
  const [seenUrl, setSeenUrl] = useState(urlValue)
  if (urlValue !== seenUrl) {
    setSeenUrl(urlValue)
    if (urlValue !== text.trim()) setText(urlValue)
  }

  // The pause below must act on the latest address and callback without restarting every time they change.
  const latest = useRef({ urlValue, commit })
  useEffect(() => { latest.current = { urlValue, commit } })

  useEffect(() => {
    const t = setTimeout(() => {
      const value = text.trim()
      if (value !== latest.current.urlValue) latest.current.commit(value)
    }, delayMs)
    return () => clearTimeout(t)
  }, [text, delayMs])

  return [text, setText] as const
}
