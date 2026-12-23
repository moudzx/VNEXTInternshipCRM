import {
  PhonecallsService,
  TasksService,
  Vn_leadsService,
  Vn_opportunitiesService,
} from '../generated'
import type { Phonecalls } from '../generated/models/PhonecallsModel'
import type { Tasks } from '../generated/models/TasksModel'
import type { Vn_leads } from '../generated/models/Vn_leadsModel'
import type { Vn_opportunities } from '../generated/models/Vn_opportunitiesModel'
import { currentUserId, PAGE_SIZE, utcDate } from '../lib/dataverse'
import { CLOSING_DAYS, staleSince } from './dealReasons'
import type { LoadPage } from './usePagedList'

/** My open Leads whose follow-up is today or earlier. Oldest first, then Hot before Cold. */
export const loadDueLeads: LoadPage<Vn_leads> = async (skipToken) => {
  const me = await currentUserId()
  return Vn_leadsService.getAll({
    select: [
      'vn_leadid',
      'vn_name',
      'vn_companyname',
      'vn_rating',
      'statuscode',
      'vn_nextstep',
      'vn_nextfollowupdate',
    ],
    filter: `statecode eq 0 and _ownerid_value eq ${me} and vn_nextfollowupdate le ${utcDate()}`,
    orderBy: ['vn_nextfollowupdate asc', 'vn_rating asc', 'vn_leadid asc'],
    maxPageSize: PAGE_SIZE,
    skipToken,
  })
}

/** Tasks and calls use the same columns, filter and order. Earliest due first, then High priority. */
async function dueActivityOptions(skipToken?: string) {
  const me = await currentUserId()
  return {
    select: ['activityid', 'subject', 'scheduledend', 'prioritycode', '_regardingobjectid_value'],
    filter: `statecode eq 0 and _ownerid_value eq ${me} and scheduledend lt ${utcDate(1)}T00:00:00Z`,
    orderBy: ['scheduledend asc', 'prioritycode desc', 'activityid asc'],
    maxPageSize: PAGE_SIZE,
    skipToken,
  }
}

export const loadDueTasks: LoadPage<Tasks> = async (skipToken) =>
  TasksService.getAll(await dueActivityOptions(skipToken))

export const loadDueCalls: LoadPage<Phonecalls> = async (skipToken) =>
  PhonecallsService.getAll(await dueActivityOptions(skipToken))

let progressCutoff = ''

/** My open deals that are at risk, closing soon, or missing a date we need to judge them. */
export const loadDeals: LoadPage<Vn_opportunities> = async (skipToken) => {
  const me = await currentUserId()
  // "Load more" must repeat the exact same filter, so the time is only set for the first page.
  if (!skipToken) progressCutoff = staleSince().toISOString()

  const needsAttention = [
    `vn_expectedclosedate le ${utcDate(CLOSING_DAYS)}`,
    `vn_nextfollowupdate lt ${utcDate()}`,
    `vn_lastprogresson lt ${progressCutoff}`,
    'vn_expectedclosedate eq null',
    'vn_nextfollowupdate eq null',
    'vn_lastprogresson eq null',
  ].join(' or ')

  return Vn_opportunitiesService.getAll({
    select: [
      'vn_opportunityid',
      'vn_name',
      '_vn_account_value',
      'vn_stage',
      'vn_total',
      'vn_expectedclosedate',
      'vn_nextfollowupdate',
      'vn_lastprogresson',
    ],
    filter: `statecode eq 0 and _ownerid_value eq ${me} and (${needsAttention})`,
    orderBy: ['vn_expectedclosedate asc', 'vn_opportunityid asc'],
    maxPageSize: PAGE_SIZE,
    skipToken,
  })
}
