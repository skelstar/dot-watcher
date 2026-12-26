// The small pictures on the New group page, drawn the same as the phone's (GroupRules.swift, RaceNumbers.swift): one
// map with the same six people in the same places, so only the rule changes. Decorative, so hidden from screen readers.

export type RuleValue = 'everyone' | 'anon' | 'organiser'

type Look = 'named' | 'faint' | 'noName' | 'hidden'

interface Person {
  id: string
  x: number
  y: number
  initials: string
  color: string
}

const ME = { x: 80, y: 58 }
const ORGANISER: Person = { id: 'org', x: 34, y: 30, initials: 'MI', color: '#1F3350' }
const CREW_MATE: Person = { id: 'crew', x: 128, y: 26, initials: 'JO', color: '#0A8F6C' }
const MEMBERS: Person[] = [
  { id: 'm1', x: 26, y: 82, initials: 'AK', color: '#C2185B' },
  { id: 'm2', x: 108, y: 76, initials: 'TE', color: '#6A3FB5' },
  { id: 'm3', x: 140, y: 88, initials: 'RU', color: '#B26A00' },
]
// On the organiser's map, the member whose map the other pictures show, where the blue dot was.
const VIEWER_AS_MEMBER: Person = { id: 'ki', x: ME.x, y: ME.y, initials: 'KI', color: '#2F80ED' }
const BLUE = '#007AFF'
const GREY = '#9EA3A8'
const GROUP_YELLOW = '#CA8A04'

function drawn(rule: RuleValue, asOrganiser: boolean): { person: Person; look: Look }[] {
  if (asOrganiser) {
    return [CREW_MATE, ...MEMBERS, VIEWER_AS_MEMBER].map(person => ({ person, look: 'named' as Look }))
  }
  const memberLook: Look = rule === 'everyone' ? 'faint' : rule === 'anon' ? 'noName' : 'hidden'
  const closeLook: Look = rule === 'organiser' ? 'hidden' : 'named'
  return [
    { person: ORGANISER, look: closeLook },
    { person: CREW_MATE, look: closeLook },
    ...MEMBERS.map(person => ({ person, look: memberLook })),
  ]
}

function Dot({ person, look }: { person: Person; look: Look }) {
  const r = 11
  if (look === 'hidden') {
    return <circle cx={person.x} cy={person.y} r={r} fill="none" stroke="#7D8580" strokeWidth={1.6} strokeDasharray="3 3" opacity={0.75} />
  }
  if (look === 'noName') {
    return (
      <g>
        <circle cx={person.x} cy={person.y} r={r} fill={GREY} stroke={GROUP_YELLOW} strokeWidth={2.2} />
        <text x={person.x} y={person.y} textAnchor="middle" dominantBaseline="central" fontSize={10} fontWeight={700} fill="#fff">?</text>
      </g>
    )
  }
  const faint = look === 'faint'
  return (
    <g>
      <circle cx={person.x} cy={person.y} r={r} fill="#fff" />
      <circle cx={person.x} cy={person.y} r={r} fill={person.color} fillOpacity={faint ? 0.22 : 1} stroke="#fff" strokeWidth={2} />
      <text x={person.x} y={person.y} textAnchor="middle" dominantBaseline="central" fontSize={9} fontWeight={700} fill={faint ? person.color : '#fff'}>
        {person.initials}
      </text>
    </g>
  )
}

/** One person's map under a rule. `asOrganiser` draws the organiser's own, the same under every rule. */
export function RulePicture({ rule, asOrganiser = false }: { rule: RuleValue; asOrganiser?: boolean }) {
  const you = asOrganiser ? ORGANISER : ME
  const showsFlag = asOrganiser || rule !== 'organiser'
  return (
    <svg viewBox="0 0 160 104" style={{ display: 'block', width: '100%', borderRadius: 9 }} aria-hidden="true">
      <rect width="160" height="104" fill="#E4ECD9" />
      <ellipse cx="130" cy="58" rx="26" ry="14" fill="#CFE0F3" />
      <path d="M-5 70 C40 60 70 90 120 62 C150 48 160 40 170 40" fill="none" stroke="#fff" strokeOpacity={0.9} strokeWidth={7} />
      <path d="M60 -5 C66 30 52 60 70 110" fill="none" stroke="#fff" strokeOpacity={0.8} strokeWidth={4} />
      {drawn(rule, asOrganiser).map(({ person, look }) => <Dot key={person.id} person={person} look={look} />)}
      <circle cx={you.x} cy={you.y} r={15} fill={BLUE} fillOpacity={0.15} />
      <circle cx={you.x} cy={you.y} r={7} fill={BLUE} stroke="#fff" strokeWidth={2.5} />
      {showsFlag && (
        <g transform={`translate(${ORGANISER.x + 7} ${ORGANISER.y - 22})`}>
          <path d="M0 0 L9 3.5 L0 7 Z" fill="#F28C28" />
          <rect width={1.4} height={12} fill="#1F3350" />
        </g>
      )}
    </svg>
  )
}

/** "People are shown by" Initials: a dot with the person's initials. */
export function InitialsPicture() {
  return (
    <svg viewBox="0 0 60 50" style={{ display: 'block', height: 52, margin: '0 auto' }} aria-hidden="true">
      <circle cx="30" cy="25" r="16.5" fill="#6A3FB5" stroke="#fff" strokeWidth={2} />
      <text x="30" y="25" textAnchor="middle" dominantBaseline="central" fontSize={13} fontWeight={700} fill="#fff">JT</text>
    </svg>
  )
}

/** "People are shown by" Number: a small dot with the number in a tag running up and to the right. */
export function NumberPicture() {
  const color = '#C2185B'
  return (
    <svg viewBox="0 0 60 50" style={{ display: 'block', height: 52, margin: '0 auto' }} aria-hidden="true">
      <g transform="translate(15 38) rotate(-45)">
        <rect x={-6} y={-6} width={12} height={12} fill={color} transform="rotate(45)" />
        <rect x={0} y={-8.5} width={33} height={17} fill={color} />
        <text x={16.5} y={0} textAnchor="middle" dominantBaseline="central" fontSize={12} fontWeight={700} fill="#fff" fontFamily="ui-monospace, Menlo, monospace">214</text>
      </g>
      <circle cx="7" cy="43" r="7" fill={color} stroke="#fff" strokeWidth={2} />
    </svg>
  )
}
