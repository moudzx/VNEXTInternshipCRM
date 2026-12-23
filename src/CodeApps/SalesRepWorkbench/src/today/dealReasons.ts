import type { Vn_opportunities } from '../generated/models/Vn_opportunitiesModel'
import { utcDate } from '../lib/dataverse'

export const CLOSING_DAYS = 30
const STALE_DAYS = 14

export type DealReason = { kind: 'risk' | 'closing' | 'missing'; text: string }

/** Progress older than this moment counts as stale. */
export function staleSince(): Date {
  return new Date(Date.now() - STALE_DAYS * 24 * 60 * 60 * 1000)
}

/** Every reason a deal is on the list, with the date behind it (BR30). */
export function dealReasons(deal: Vn_opportunities): DealReason[] {
  const reasons: DealReason[] = []
  const today = utcDate()
  const close = deal.vn_expectedclosedate
  const followUp = deal.vn_nextfollowupdate
  const progress = deal.vn_lastprogresson

  if (!close) {
    reasons.push({ kind: 'missing', text: 'Data unavailable: Expected Close Date' })
  } else if (close < today) {
    reasons.push({ kind: 'risk', text: `At risk: expected close ${close} has passed` })
  } else if (close <= utcDate(CLOSING_DAYS)) {
    reasons.push({ kind: 'closing', text: `Closing soon: ${close}` })
  }

  if (!progress) {
    reasons.push({ kind: 'missing', text: 'Data unavailable: Last Progress On' })
  } else if (new Date(progress) < staleSince()) {
    const day = progress.slice(0, 10)
    reasons.push({ kind: 'risk', text: `At risk: no progress since ${day}` })
  }

  if (!followUp) {
    reasons.push({ kind: 'missing', text: 'Data unavailable: Next Follow-up Date' })
  } else if (followUp < today) {
    reasons.push({ kind: 'risk', text: `At risk: follow-up ${followUp} was missed` })
  }

  return reasons
}
