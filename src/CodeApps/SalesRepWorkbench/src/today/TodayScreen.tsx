import { ActivityRow } from './ActivityRow'
import { DealRow } from './DealRow'
import { LeadRow } from './LeadRow'
import { loadDeals, loadDueCalls, loadDueLeads, loadDueTasks } from './queries'
import { QueueList } from './QueueList'

export function TodayScreen() {
  return (
    <>
      <QueueList
        title="Leads to follow up"
        emptyText="None of your Leads need a follow-up today."
        loadPage={loadDueLeads}
        getKey={(lead) => lead.vn_leadid}
        renderRow={(lead, reload) => <LeadRow lead={lead} onSaved={reload} />}
      />
      <QueueList
        title="Tasks due"
        emptyText="You have no Tasks due today or overdue."
        loadPage={loadDueTasks}
        getKey={(task) => task.activityid}
        renderRow={(task) => <ActivityRow table="task" activity={task} />}
      />
      <QueueList
        title="Calls due"
        emptyText="You have no Phone Calls due today or overdue."
        loadPage={loadDueCalls}
        getKey={(call) => call.activityid}
        renderRow={(call) => <ActivityRow table="phonecall" activity={call} />}
      />
      <QueueList
        title="Deals that need attention"
        emptyText="None of your open deals are at risk or closing in the next 30 days."
        loadPage={loadDeals}
        getKey={(deal) => deal.vn_opportunityid}
        renderRow={(deal) => <DealRow deal={deal} />}
      />
    </>
  )
}
