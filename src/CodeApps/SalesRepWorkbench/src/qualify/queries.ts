import {
  AccountsService,
  ContactsService,
  Vn_leadsService,
  Vn_QualifyLeadService,
} from '../generated'
import type { Accounts } from '../generated/models/AccountsModel'
import type { Contacts } from '../generated/models/ContactsModel'
import type { Vn_leads } from '../generated/models/Vn_leadsModel'
import { currentUserId, PAGE_SIZE, unwrap } from '../lib/dataverse'
import type { LoadPage } from '../today/usePagedList'

const CONTACTED = 127440001

/** My open Leads that are Contacted. Only these can be qualified. */
export const loadContactedLeads: LoadPage<Vn_leads> = async (skipToken) => {
  const me = await currentUserId()
  return Vn_leadsService.getAll({
    select: ['vn_leadid', 'vn_name', 'vn_companyname', 'vn_rating', 'vn_nextfollowupdate'],
    filter: `statecode eq 0 and statuscode eq ${CONTACTED} and _ownerid_value eq ${me}`,
    orderBy: ['vn_nextfollowupdate asc', 'vn_rating asc', 'vn_leadid asc'],
    maxPageSize: PAGE_SIZE,
    skipToken,
  })
}

/** One Lead with everything the assessment shows, and its version number. */
export async function getLead(id: string): Promise<Vn_leads> {
  const result = await Vn_leadsService.get(id, {
    select: [
      'vn_leadid',
      'vn_name',
      'vn_firstname',
      'vn_lastname',
      'vn_companyname',
      'vn_email',
      'vn_phone',
      'vn_need',
      'vn_budget',
      'vn_rating',
      'vn_nextstep',
      'vn_nextfollowupdate',
      'versionnumber',
    ],
  })
  return unwrap(result)
}

/** A dropdown needs every choice, so this keeps asking until there are no more pages. */
async function allPages<T>(loadPage: LoadPage<T>): Promise<T[]> {
  const rows: T[] = []
  let skipToken: string | undefined
  do {
    const result = await loadPage(skipToken)
    rows.push(...unwrap(result))
    skipToken = result.skipToken
  } while (skipToken)
  return rows
}

export function getAccounts(): Promise<Accounts[]> {
  return allPages((skipToken) =>
    AccountsService.getAll({
      select: ['accountid', 'name', 'createdon', '_ownerid_value'],
      filter: 'statecode eq 0',
      orderBy: ['name asc', 'accountid asc'],
      maxPageSize: PAGE_SIZE,
      skipToken,
    }),
  )
}

export function getContacts(accountId: string): Promise<Contacts[]> {
  return allPages((skipToken) =>
    ContactsService.getAll({
      select: ['contactid', 'fullname', 'emailaddress1'],
      filter: `statecode eq 0 and _parentcustomerid_value eq ${accountId}`,
      orderBy: ['fullname asc', 'contactid asc'],
      maxPageSize: PAGE_SIZE,
      skipToken,
    }),
  )
}

export type QualifyRequest = {
  lead: Vn_leads
  opportunityName: string
  closeDate: string
  accountId?: string
  contactId?: string
}

export type QualifyResult = {
  OpportunityId: string
  AccountId: string
  ContactId: string
  WasAlreadyQualified: boolean
}

/** Calls the vn_QualifyLead Custom API. The plug-in creates everything, or nothing. */
export async function qualifyLead(request: QualifyRequest): Promise<QualifyResult> {
  const result = await Vn_QualifyLeadService.vn_QualifyLead(
    request.lead.vn_leadid,
    request.opportunityName.trim(),
    `${request.closeDate}T00:00:00Z`,
    String(request.lead.versionnumber),
    request.accountId,
    request.contactId,
  )
  return unwrap(result) as QualifyResult
}
