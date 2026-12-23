import { useState, type FormEvent } from 'react'
import type { Vn_leads } from '../generated/models/Vn_leadsModel'
import { saveErrorText, utcDate } from '../lib/dataverse'
import { AccountSelect, ContactSelect } from './CustomerFields'
import { qualifyLead, type QualifyResult } from './queries'

type CustomerPath = 'reuseBoth' | 'reuseAccount' | 'createBoth'

const PATHS: { value: CustomerPath; label: string }[] = [
  { value: 'reuseBoth', label: 'Existing Account and existing Contact' },
  { value: 'reuseAccount', label: 'Existing Account, new Contact' },
  { value: 'createBoth', label: 'New Account and new Contact' },
]

type Props = {
  lead: Vn_leads
  reloading: boolean
  onReload: () => void
  onQualified: (result: QualifyResult) => void
}

export function QualifyForm({ lead, reloading, onReload, onQualified }: Props) {
  const [name, setName] = useState(lead.vn_name)
  const [closeDate, setCloseDate] = useState('')
  const [path, setPath] = useState<CustomerPath>()
  const [accountId, setAccountId] = useState('')
  const [contactId, setContactId] = useState('')
  const [confirmed, setConfirmed] = useState(false)
  const [sending, setSending] = useState(false)
  const [errorText, setErrorText] = useState('')

  const person = [lead.vn_firstname, lead.vn_lastname].filter(Boolean).join(' ')
  const reusesAccount = path === 'reuseBoth' || path === 'reuseAccount'

  function choosePath(next: CustomerPath) {
    setPath(next)
    setContactId('')
    setConfirmed(false)
  }

  function chooseAccount(id: string) {
    setAccountId(id)
    setContactId('') // a Contact belongs to one Account
    setConfirmed(false)
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    // An empty id would mean "create a new one", so never send a reuse path without its records.
    if ((reusesAccount && !accountId) || (path === 'reuseBoth' && !contactId)) {
      setErrorText('Choose the existing records first, or pick another customer option.')
      return
    }
    setSending(true)
    setErrorText('')
    try {
      const result = await qualifyLead({
        lead,
        opportunityName: name,
        closeDate,
        accountId: reusesAccount ? accountId : undefined,
        contactId: path === 'reuseBoth' ? contactId : undefined,
      })
      onQualified(result)
    } catch (error) {
      setErrorText(saveErrorText(error))
      setSending(false)
    }
  }

  return (
    <form className="qualify-form" onSubmit={submit}>
      <label>
        Opportunity name
        <input
          value={name}
          onChange={(event) => setName(event.target.value)}
          maxLength={200}
          required
        />
      </label>
      <label>
        Expected close date
        <input
          type="date"
          value={closeDate}
          min={utcDate()}
          onChange={(event) => setCloseDate(event.target.value)}
          required
        />
      </label>

      <fieldset>
        <legend>Customer</legend>
        {PATHS.map((option) => (
          <label key={option.value} className="choice">
            <input
              type="radio"
              name="path"
              checked={path === option.value}
              onChange={() => choosePath(option.value)}
              required
            />
            {option.label}
          </label>
        ))}
      </fieldset>

      {reusesAccount && <AccountSelect value={accountId} onChange={chooseAccount} />}
      {path === 'reuseBoth' && accountId && (
        <ContactSelect
          key={accountId}
          accountId={accountId}
          value={contactId}
          onChange={setContactId}
        />
      )}

      {(path === 'reuseAccount' || path === 'createBoth') && (
        <label className="choice">
          <input
            type="checkbox"
            checked={confirmed}
            onChange={(event) => setConfirmed(event.target.checked)}
            required
          />
          {path === 'createBoth'
            ? `Yes, create the Account “${lead.vn_companyname ?? ''}” and the Contact “${person}”`
            : `Yes, create the Contact “${person}” under this Account`}
        </label>
      )}

      {errorText && (
        <p className="message error" role="alert">
          {errorText}
        </p>
      )}

      <div className="actions">
        <button type="submit" className="primary" disabled={sending || reloading}>
          {sending ? 'Qualifying…' : 'Qualify Lead'}
        </button>
        <button type="button" onClick={onReload} disabled={sending || reloading}>
          {reloading ? 'Reloading…' : 'Reload Lead'}
        </button>
      </div>
    </form>
  )
}
