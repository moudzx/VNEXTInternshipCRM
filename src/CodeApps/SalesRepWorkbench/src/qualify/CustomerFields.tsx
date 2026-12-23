import { useCallback } from 'react'
import { displayText } from '../lib/dataverse'
import { useLoad } from '../lib/useLoad'
import { getAccounts, getContacts } from './queries'

type SelectProps = {
  value: string
  onChange: (id: string) => void
}

export function AccountSelect({ value, onChange }: SelectProps) {
  const { data: accounts, error, loading, reload } = useLoad(getAccounts)

  if (error) return <LoadError what="Accounts" onRetry={reload} />
  return (
    <label>
      Account
      <select value={value} onChange={(event) => onChange(event.target.value)} required>
        <option value="">{loading ? 'Loading…' : 'Choose an Account'}</option>
        {accounts?.map((account) => (
          <option key={account.accountid} value={account.accountid}>
            {account.name} ({displayText(account, '_ownerid_value')},{' '}
            {displayText(account, 'createdon')})
          </option>
        ))}
      </select>
    </label>
  )
}

export function ContactSelect({ accountId, value, onChange }: SelectProps & { accountId: string }) {
  const load = useCallback(() => getContacts(accountId), [accountId])
  const { data: contacts, error, loading, reload } = useLoad(load)

  if (error) return <LoadError what="Contacts" onRetry={reload} />
  if (contacts?.length === 0) {
    return (
      <p className="message">
        This Account has no active Contacts. Choose “Existing Account, new Contact” instead.
      </p>
    )
  }
  return (
    <label>
      Contact
      <select value={value} onChange={(event) => onChange(event.target.value)} required>
        <option value="">{loading ? 'Loading…' : 'Choose a Contact'}</option>
        {contacts?.map((contact) => (
          <option key={contact.contactid} value={contact.contactid}>
            {contact.fullname}
            {contact.emailaddress1 && ` (${contact.emailaddress1})`}
          </option>
        ))}
      </select>
    </label>
  )
}

function LoadError({ what, onRetry }: { what: string; onRetry: () => void }) {
  return (
    <p className="message error" role="alert">
      Couldn't load the {what}.{' '}
      <button type="button" onClick={onRetry}>
        Try again
      </button>
    </p>
  )
}
