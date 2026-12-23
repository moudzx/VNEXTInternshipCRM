import type { ReactNode } from 'react'
import { isAccessDenied } from '../lib/dataverse'
import { usePagedList, type LoadPage } from './usePagedList'

type Props<T> = {
  title: string
  emptyText: string
  loadPage: LoadPage<T>
  getKey: (row: T) => string
  renderRow: (row: T, reload: () => void) => ReactNode
}

export function QueueList<T>({ title, emptyText, loadPage, getKey, renderRow }: Props<T>) {
  const { rows, status, error, nextToken, loadMore, reload } = usePagedList(loadPage)

  return (
    <section className="queue" aria-busy={status === 'loading'}>
      <header>
        <h2>{title}</h2>
        <button type="button" onClick={reload} disabled={status === 'loading'}>
          Refresh
        </button>
      </header>

      {status === 'error' && (
        <p className="message error" role="alert">
          {isAccessDenied(error)
            ? "You don't have access to these records."
            : "Couldn't load this list. Check your connection and press Refresh."}
        </p>
      )}

      {status === 'ready' && rows.length === 0 && <p className="message">{emptyText}</p>}

      <ul>
        {rows.map((row) => (
          <li key={getKey(row)}>{renderRow(row, reload)}</li>
        ))}
      </ul>

      {status === 'loading' && (
        <p className="message" role="status">
          Loading…
        </p>
      )}

      {status === 'ready' && nextToken && (
        <button type="button" onClick={loadMore}>
          Load more
        </button>
      )}
    </section>
  )
}
