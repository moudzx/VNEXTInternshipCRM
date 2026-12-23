import { useEffect, useState } from 'react'

/** Loads one thing and remembers it. Wrap load in useCallback, or define it outside the component. */
export function useLoad<T>(load: () => Promise<T>) {
  const [data, setData] = useState<T>()
  const [error, setError] = useState<unknown>()
  const [loading, setLoading] = useState(true)
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    let active = true // false once the screen moves on, so a late answer is ignored
    load()
      .then((result) => {
        if (active) setData(result)
      })
      .catch((problem) => {
        if (active) setError(problem)
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [load, attempt])

  function reload() {
    setLoading(true)
    setError(undefined)
    setAttempt(attempt + 1)
  }

  return { data, error, loading, reload }
}
