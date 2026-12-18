import type { EventTheme } from './skin'

const copy = {
  community: {
    wallLabel: 'COMMUNITY WALL',
    heroEyebrow: 'LIVE CONVERSATION',
    heroLead: 'The room is',
    heroEmphasis: 'yours.',
    heroDescription: 'Approved questions and moments from {eventName}.',
    adminLabel: 'PRIVATE CONTROL ROOM',
    wallTitle: '{eventName} | COMMUNITY WALL',
    adminTitle: '{eventName} | PRIVATE CONTROL ROOM',
  },
  copilotday: {
    wallLabel: 'Live wall',
    heroEyebrow: 'Live conversation',
    heroLead: 'Turn ideas into',
    heroEmphasis: 'reality.',
    heroDescription: 'Approved questions and moments from {eventName}.',
    adminLabel: 'Staff console',
    wallTitle: 'Live wall · {eventName}',
    adminTitle: 'Staff console · {eventName}',
  },
} satisfies Record<EventTheme, {
  wallLabel: string
  heroEyebrow: string
  heroLead: string
  heroEmphasis: string
  heroDescription: string
  adminLabel: string
  wallTitle: string
  adminTitle: string
}>

export function getThemeCopy(theme?: string) {
  return copy[theme === 'copilotday' ? 'copilotday' : 'community']
}

export function withEventName(template: string, eventName: string) {
  return template.replace('{eventName}', eventName)
}
