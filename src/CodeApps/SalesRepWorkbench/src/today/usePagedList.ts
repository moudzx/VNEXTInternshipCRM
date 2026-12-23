import { useCallback, useEffect, useState } from 'react'
import type { IOperationResult } from '@microsoft/power-apps/data'
import { unwrap } from '../lib/dataverse'

export type LoadPage<T> = (skipToken?: string) => Promise<IOperationResult<T[]>>

type ListState<T> = {
  rows: T[]
  status: 'loading' | 'ready' | 'error'
  error?: unknown
  nextToken?: string
}

/** Loads a list page by page. loadPage must be defined outside the component. */
export function usePagedList<T>(loadPage: LoadPage<T>) {
  const [state, setState] = useState<ListState<T>>({ rows: [], status: 'loading' })

  const fetchPage = useCallback(
    async (token?: string) => {
      try {
        const result = await loadPage(token)
        const page = unwrap(result)
        setState((old) => ({
          rows: token ? [...old.rows, ...page] : page,
          status: 'ready',
          nextToken: result.skipToken,
        }))
      } catch (error) {
        setState((old) => ({ ...old, status: 'error', error }))
      }
    },
    [loadPage],
  )

  useEffect(() => {
    void fetchPage()
  }, [fetchPage])

  function load(token?: string) {
    setState((old) => ({ ...old, status: 'loading', error: undefined }))
    void fetchPage(token)
  }

  return {
    ...state,
    loadMore: () => load(state.nextToken),
    reload: () => load(),
  }
}
