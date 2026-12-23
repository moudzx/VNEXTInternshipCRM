import type { Vn_leads } from '../generated/models/Vn_leadsModel'
import { displayText, recordUrl } from '../lib/dataverse'

/** The Lead's details, read-only. Corrections are made in VNEXT CRM. */
export function LeadSummary({ lead }: { lead: Vn_leads }) {
  const facts: [label: string, value: string | undefined][] = [
    ['Company', lead.vn_companyname],
    ['Person', [lead.vn_firstname, lead.vn_lastname].filter(Boolean).join(' ')],
    ['Email', lead.vn_email],
    ['Phone', lead.vn_phone],
    ['Need', lead.vn_need],
    ['Budget', displayText(lead, 'vn_budget')],
    ['Rating', displayText(lead, 'vn_rating')],
    ['Next step', lead.vn_nextstep],
    ['Next follow-up', lead.vn_nextfollowupdate],
  ]

  return (
    <section className="lead-summary">
      <h2>{lead.vn_name}</h2>
      <dl>
        {facts.map(([label, value]) => (
          <div key={label}>
            <dt>{label}</dt>
            <dd>{value || 'Not set'}</dd>
          </div>
        ))}
      </dl>
      <a href={recordUrl('vn_lead', lead.vn_leadid)} target="_blank" rel="noreferrer">
        Open in VNEXT CRM
      </a>
    </section>
  )
}
