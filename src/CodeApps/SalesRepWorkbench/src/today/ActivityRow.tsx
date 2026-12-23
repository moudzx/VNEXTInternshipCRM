import type { Phonecalls } from '../generated/models/PhonecallsModel'
import type { Tasks } from '../generated/models/TasksModel'
import { displayText, recordUrl } from '../lib/dataverse'

type Props = {
  table: 'task' | 'phonecall'
  activity: Tasks | Phonecalls
}

export function ActivityRow({ table, activity }: Props) {
  const regarding = displayText(activity, '_regardingobjectid_value')
  const details = [
    `Due ${displayText(activity, 'scheduledend')}`,
    `${displayText(activity, 'prioritycode')} priority`,
    regarding && `About ${regarding}`,
  ]

  return (
    <>
      <a href={recordUrl(table, activity.activityid)} target="_blank" rel="noreferrer">
        {activity.subject}
      </a>
      <p className="details">{details.filter(Boolean).join(' · ')}</p>
    </>
  )
}
