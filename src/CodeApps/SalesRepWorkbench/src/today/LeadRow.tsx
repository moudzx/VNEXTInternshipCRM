import { useState, type FormEvent } from 'react'
import { Vn_leadsService } from '../generated'
import type { Vn_leads } from '../generated/models/Vn_leadsModel'
import { displayText, recordUrl, saveErrorText, unwrap } from '../lib/dataverse'

type Props = {
  lead: Vn_leads
  onSaved: () => void
}

export function LeadRow({ lead, onSaved }: Props) {
  const [editing, setEditing] = useState(false)
  const details = [
    lead.vn_companyname,
    displayText(lead, 'vn_rating'),
    displayText(lead, 'statuscode'),
    `Follow-up ${lead.vn_nextfollowupdate}`,
  ]

  return (
    <>
      <a href={recordUrl('vn_lead', lead.vn_leadid)} target="_blank" rel="noreferrer">
        {lead.vn_name}
      </a>
      <p className="details">{details.filter(Boolean).join(' · ')}</p>
      {editing ? (
        <LeadEditForm
          lead={lead}
          onCancel={() => setEditing(false)}
          onSaved={() => {
            setEditing(false)
            onSaved()
          }}
        />
      ) : (
        <div className="next-step">
          <p>Next step: {lead.vn_nextstep || 'not set'}</p>
          <button
            type="button"
            aria-label={`Edit next step for ${lead.vn_name}`}
            onClick={() => setEditing(true)}
          >
            Edit
          </button>
        </div>
      )}
    </>
  )
}

function LeadEditForm({ lead, onSaved, onCancel }: Props & { onCancel: () => void }) {
  const [nextStep, setNextStep] = useState(lead.vn_nextstep ?? '')
  const [followUp, setFollowUp] = useState(lead.vn_nextfollowupdate)
  const [saving, setSaving] = useState(false)
  const [errorText, setErrorText] = useState('')

  async function save(event: FormEvent) {
    event.preventDefault()
    setSaving(true)
    setErrorText('')
    try {
      const result = await Vn_leadsService.update(lead.vn_leadid, {
        vn_nextstep: nextStep.trim(),
        vn_nextfollowupdate: followUp,
      })
      unwrap(result)
      onSaved()
    } catch (error) {
      setErrorText(saveErrorText(error))
      setSaving(false)
    }
  }

  return (
    <form className="edit-form" onSubmit={save}>
      <label>
        Next step
        <input
          value={nextStep}
          onChange={(event) => setNextStep(event.target.value)}
          maxLength={500}
          required
          autoFocus
        />
      </label>
      <label>
        Next follow-up
        <input
          type="date"
          value={followUp}
          onChange={(event) => setFollowUp(event.target.value)}
          required
        />
      </label>
      <button type="submit" disabled={saving}>
        {saving ? 'Saving…' : 'Save'}
      </button>
      <button type="button" onClick={onCancel} disabled={saving}>
        Cancel
      </button>
      {errorText && (
        <p className="message error" role="alert">
          {errorText}
        </p>
      )}
    </form>
  )
}
