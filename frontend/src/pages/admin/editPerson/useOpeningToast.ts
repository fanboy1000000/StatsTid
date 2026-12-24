// One number per opening of the person drawer (K6, rulings 25 and 32). The host keys the drawer by
// that number, so an instance that is gone is an earlier opening: what its late answers say is told
// in a toast that names the person, and they change nothing else.
import { useCallback, useEffect, useRef } from 'react'
import { useToast } from '../../../components/ui/Toast'

export function useOpeningToast(personName: string) {
  const { toast } = useToast()
  const alive = useRef(true)
  useEffect(() => {
    alive.current = true
    return () => {
      alive.current = false
    }
  }, [])
  const tell = useCallback(
    (opts: Parameters<typeof toast>[0]) =>
      toast(alive.current ? opts : { ...opts, title: `${personName}: ${opts.title}` }),
    [toast, personName],
  )
  return { alive, toast: tell }
}
