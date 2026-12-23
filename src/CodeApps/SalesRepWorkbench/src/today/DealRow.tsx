import type { Vn_opportunities } from '../generated/models/Vn_opportunitiesModel'
import { displayText, recordUrl } from '../lib/dataverse'
import { dealReasons } from './dealReasons'

export function DealRow({ deal }: { deal: Vn_opportunities }) {
  const details = [
    displayText(deal, '_vn_account_value'),
    displayText(deal, 'vn_stage'),
    displayText(deal, 'vn_total'),
  ]

  return (
    <>
      <a
        href={recordUrl('vn_opportunity', deal.vn_opportunityid)}
        target="_blank"
        rel="noreferrer"
      >
        {deal.vn_name}
      </a>
      <p className="details">{details.filter(Boolean).join(' · ')}</p>
      {dealReasons(deal).map((reason) => (
        <p key={reason.text} className={`reason ${reason.kind}`}>
          {reason.text}
        </p>
      ))}
    </>
  )
}
