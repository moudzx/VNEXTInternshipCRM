import { useCallback, useState } from 'react'
import { displayText, isAccessDenied } from '../lib/dataverse'
import { useLoad } from '../lib/useLoad'
import { QueueList } from '../today/QueueList'
import { LeadSummary } from './LeadSummary'
import { getLead, loadContactedLeads, type QualifyResult } from './queries'
import { QualifyForm } from './QualifyForm'
import { QualifyResultView } from './QualifyResultView'

/** Step 1: choose a Lead. Step 2: assess and qualify it. */
export function QualifyScreen() {
  const [leadId, setLeadId] = useState<string>()

  if (leadId) return <QualifyLead leadId={leadId} onBack={() => setLeadId(undefined)} />

  return (
    <QueueList
      title="Leads ready to qualify"
      emptyText="You have no Contacted Leads. A Lead must be Contacted before you can qualify it."
      loadPage={loadContactedLeads}
      getKey={(lead) => lead.vn_leadid}
      renderRow={(lead) => (
        <div className="next-step">
          <div>
            <strong>{lead.vn_name}</strong>
            <p className="details">
              {[lead.vn_companyname, displayText(lead, 'vn_rating')].filter(Boolean).join(' · ')}
            </p>
          </div>
          <button
            type="button"
            aria-label={`Qualify ${lead.vn_name}`}
            onClick={() => setLeadId(lead.vn_leadid)}
          >
            Qualify
          </button>
        </div>
      )}
    />
  )
}

function QualifyLead({ leadId, onBack }: { leadId: string; onBack: () => void }) {
  const load = useCallback(() => getLead(leadId), [leadId])
  const { data: lead, error, loading, reload } = useLoad(load)
  const [result, setResult] = useState<QualifyResult>()

  return (
    <>
      <button type="button" onClick={onBack}>
        Back to Leads
      </button>

      {error !== undefined && (
        <p className="message error" role="alert">
          {isAccessDenied(error) ? "You don't have access to this Lead." : "Couldn't load the Lead."}{' '}
          <button type="button" onClick={reload}>
            Try again
          </button>
        </p>
      )}
      {loading && !lead && (
        <p className="message" role="status">
          Loading…
        </p>
      )}

      {result && <QualifyResultView result={result} />}
      {lead && !result && (
        <>
          <LeadSummary lead={lead} />
          <QualifyForm lead={lead} reloading={loading} onReload={reload} onQualified={setResult} />
        </>
      )}
    </>
  )
}
