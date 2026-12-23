import { recordUrl } from '../lib/dataverse'
import type { QualifyResult } from './queries'

export function QualifyResultView({ result }: { result: QualifyResult }) {
  const records = [
    { label: 'Opportunity', table: 'vn_opportunity', id: result.OpportunityId },
    { label: 'Account', table: 'account', id: result.AccountId },
    { label: 'Contact', table: 'contact', id: result.ContactId },
  ]

  return (
    <section role="status">
      <h2>{result.WasAlreadyQualified ? 'This Lead was already qualified' : 'Lead qualified'}</h2>
      {result.WasAlreadyQualified && <p>Nothing new was created. These are its records:</p>}
      <ul>
        {records.map((record) => (
          <li key={record.table}>
            <a href={recordUrl(record.table, record.id)} target="_blank" rel="noreferrer">
              Open {record.label}
            </a>{' '}
            <span className="record-id">{record.id}</span>
          </li>
        ))}
      </ul>
    </section>
  )
}
