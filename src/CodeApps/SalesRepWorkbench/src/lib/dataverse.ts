import type { IOperationResult } from '@microsoft/power-apps/data'
import { WhoAmIService } from '../generated'

export const PAGE_SIZE = 50

const APP_URL =
  'https://moss.crm4.dynamics.com/main.aspx?appid=d4544986-58e8-f111-84e7-7ced8d420da8'

/** Turns a failed result into a normal error, so screens only handle one kind of failure. */
export function unwrap<T>(result: IOperationResult<T>): T {
  if (!result.success) throw result.error ?? new Error('The request failed.')
  return result.data
}

let userId: Promise<string> | undefined

/** The signed-in user's Dataverse id. Asked once, then remembered. */
export function currentUserId(): Promise<string> {
  userId ??= WhoAmIService.WhoAmI()
    .then((result) => String(unwrap(result).UserId))
    .catch((error) => {
      userId = undefined // let the next try ask again
      throw error
    })
  return userId
}

/** A UTC date as yyyy-mm-dd. 0 is today, 1 is tomorrow, 30 is 30 days from now. */
export function utcDate(daysFromNow = 0): string {
  const date = new Date()
  date.setUTCDate(date.getUTCDate() + daysFromNow)
  return date.toISOString().slice(0, 10)
}

export function isAccessDenied(error: unknown): boolean {
  const status = (error as { status?: number } | null)?.status
  return status === 401 || status === 403
}

/** Link that opens a record in the VNEXT CRM app. */
export function recordUrl(table: string, id: string): string {
  return `${APP_URL}&pagetype=entityrecord&etn=${table}&id=${id}`
}

/** The message to show when a save fails. Our plug-in rules start with a code like CRM001. */
export function saveErrorText(error: unknown): string {
  if (isAccessDenied(error)) return "You don't have permission to change this record."
  const message = String((error as { message?: string } | null)?.message ?? '')
  const rule = /CRM\d{3}[^"\\]*/.exec(message)
  return rule ? rule[0] : "Couldn't save. Check your connection and try again."
}

/** The display text Dataverse sends next to a value, such as an Account's name for its id. */
export function displayText(row: object, column: string): string | undefined {
  const key = `${column}@OData.Community.Display.V1.FormattedValue`
  return (row as Record<string, string | undefined>)[key]
}
