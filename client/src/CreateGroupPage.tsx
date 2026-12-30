import { useState, type CSSProperties, type FormEvent, type KeyboardEvent, type ReactNode } from 'react'
import { apiHeaders } from './apiHeaders.ts'
import { useAuthSession } from './useAuthSession.ts'
import SignInPanel from './SignInPanel.tsx'
import JoinLocationPicker, { type LatLon } from './JoinLocationPicker.tsx'
import { parseGpxCoordinates, parseGpxWaypoints, type GpxWaypoint } from './gpx.ts'
import { InitialsPicture, NumberPicture, RulePicture, type RuleValue } from './GroupPictures.tsx'

interface Props {
  serverUrl: string
}

/** What POST /sessions sends back (the parts this page uses). */
interface CreatedGroup {
  sessionId: string
  sessionName: string
  inviteCode: string
  endsAt?: string | null
  /** A group with a watch code is watched with that, not its invite code. */
  watchCode?: string | null
}

const MAX_NAME = 30

// How far from the spot someone can join (the server allows these four).
const RANGES = [50, 100, 250, 500]

// Letters and numbers that can't be mistaken for each other when read out or printed (no 0/O, 1/I/L).
const CODE_ALPHABET = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789'

/** A fresh 6-character entry code, for the organiser to keep or change. */
function generateEntryCode(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(6))
  return Array.from(bytes, b => CODE_ALPHABET[b % CODE_ALPHABET.length]).join('')
}

/** An entry code as typed: letters and numbers only, capitals, at most 8 (EntryCode.cs). */
function cleanEntryCode(value: string): string {
  return value.toUpperCase().replace(/[^A-Z0-9]/g, '').slice(0, 8)
}

// The phone's "Ends after" choices (CreateSessionView.swift), in hours.
const LENGTHS: { hours: number; label: string }[] = [
  { hours: 3, label: '3 hours' },
  { hours: 6, label: '6 hours' },
  { hours: 12, label: '12 hours' },
  { hours: 24, label: '24 hours' },
]

// Who sees whom (GroupRules.swift). The server only accepts these three.
const RULES: { value: string; name: string; note: string; organiserSees: string; afterEnd: string }[] = [
  {
    value: 'everyone', name: 'Everyone', note: 'Members see each other by name.',
    organiserSees: 'Everyone in the group sees your name and location while you’re out on Go.',
    afterEnd: 'After that, members who aren’t your crew no longer see who you are.',
  },
  {
    value: 'anon', name: 'No names', note: 'Members see where everyone is, but not who. Their crew and you still show by name.',
    organiserSees: 'Everyone in the group sees your name and location while you’re out on Go.',
    afterEnd: 'After that, members who aren’t crew see each other as anyone else would: a grey dot nearby, or nothing.',
  },
  {
    value: 'organiser', name: 'Organiser only', note: 'Members see nobody, not even their crew or you. Only you see everyone. For a rogaine.',
    organiserSees: 'Nobody in the group sees you. You see everyone in it until it ends.',
    afterEnd: 'After that, you stop seeing them, and they see their crew again.',
  },
]

const SHOWN_BY: { value: string; name: string; note: string }[] = [
  { value: 'initials', name: 'Initials', note: 'Everyone is shown by their initials, as in any group.' },
  { value: 'number', name: 'Number', note: 'Everyone types the number they were given, like a bib, when they join. Crew still see initials.' },
]

function endText(hours: number, now: Date): string {
  const end = new Date(now.getTime() + hours * 3_600_000)
  return end.toLocaleString(undefined, hours < 24
    ? { weekday: 'short', hour: 'numeric', minute: '2-digit' }
    : { weekday: 'short', day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' })
}

/**
 * /group/create: make a group from a computer, the same as the phone's New group sheet (.ai/plans/create-group-sheet.md).
 * Nearby joining comes first, since where people can join from is what an organiser sets up from a desk. A summary
 * with the Create button stays beside the form on a wide screen and follows it on a narrow one.
 */
export default function CreateGroupPage({ serverUrl }: Props) {
  const session = useAuthSession()
  const [signInOpen, setSignInOpen] = useState(false)
  const [name, setName] = useState('')
  const [hours, setHours] = useState(12)
  const [rule, setRule] = useState('everyone')
  const [shownBy, setShownBy] = useState('initials')
  const [allowGuests, setAllowGuests] = useState(false)
  const [alertOnJoin, setAlertOnJoin] = useState(false)
  const [nearby, setNearby] = useState(false)
  const [radius, setRadius] = useState(100)
  const [point, setPoint] = useState<LatLon | null>(null)
  const [askForCode, setAskForCode] = useState(false)
  const [entryCode, setEntryCode] = useState('')
  const [locating, setLocating] = useState(false)
  const [locateFailed, setLocateFailed] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [created, setCreated] = useState<CreatedGroup | null>(null)
  const [copied, setCopied] = useState<string | null>(null)
  const [madeEntryCode, setMadeEntryCode] = useState<string | null>(null)
  // An optional route: the file's text and name, kept until the group exists and the route can go to it.
  const [gpx, setGpx] = useState<{ name: string; text: string; coords: [number, number][]; waypoints: GpxWaypoint[] } | null>(null)
  const [gpxError, setGpxError] = useState<string | null>(null)
  const [routeResult, setRouteResult] = useState<'uploaded' | 'failed' | null>(null)

  const trimmed = name.trim()
  const ruleInfo = RULES.find(r => r.value === rule) ?? RULES[0]
  const shownByInfo = SHOWN_BY.find(s => s.value === shownBy) ?? SHOWN_BY[0]
  const codeValid = entryCode.length >= 4
  const missing = trimmed === '' ? 'Add a name'
    : nearby && !point ? 'Choose where people can join from'
    : nearby && askForCode && !codeValid ? 'Finish the entry code (4 to 8 letters or numbers)'
    : null

  // Starts the pin at the browser's position, which on a laptop can be a few hundred metres out: the map moves it.
  function findMe() {
    if (!navigator.geolocation) { setLocateFailed(true); return }
    setLocating(true)
    setLocateFailed(false)
    navigator.geolocation.getCurrentPosition(
      pos => { setPoint({ latitude: pos.coords.latitude, longitude: pos.coords.longitude }); setLocating(false) },
      () => { setLocateFailed(true); setLocating(false) },
      { timeout: 10_000 },
    )
  }

  async function pickGpx(file: File | undefined) {
    if (!file) return
    setGpxError(null)
    try {
      const text = await file.text()
      const coords = parseGpxCoordinates(text)
      if (coords.length < 2) throw new Error('That file has no route in it.')
      setGpx({ name: file.name, text, coords, waypoints: parseGpxWaypoints(text) })
    } catch (e) {
      setGpx(null)
      setGpxError(e instanceof Error ? e.message : 'Couldn’t read that file.')
    }
  }

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (missing || busy) return
    setBusy(true)
    setError(null)
    try {
      const res = await fetch(`${serverUrl}/sessions`, {
        method: 'POST',
        headers: { ...apiHeaders(), 'Content-Type': 'application/json' },
        body: JSON.stringify({
          sessionName: trimmed, maxLengthHours: hours, visibility: rule, shownBy, allowGuests, alertOnJoin,
          ...(nearby && point ? {
            nearby: true, nearbyRadiusMeters: radius, latitude: point.latitude, longitude: point.longitude,
            ...(askForCode ? { entryCode } : {}),
          } : {}),
        }),
      })
      if (res.ok) {
        setMadeEntryCode(nearby && askForCode ? entryCode : null)
        const group = await res.json() as CreatedGroup
        // The group exists now. A route that won't go up doesn't undo it: the admin page can add it again.
        if (gpx) {
          const up = await fetch(`${serverUrl}/sessions/${group.sessionId}/route`, {
            method: 'POST',
            headers: { ...apiHeaders(), 'Content-Type': 'application/gpx+xml' },
            body: gpx.text,
          }).catch(() => null)
          setRouteResult(up?.ok ? 'uploaded' : 'failed')
        }
        setCreated(group)
        return
      }
      const body = await res.json().catch(() => null) as { error?: string; reason?: string } | null
      if (res.status === 409) setError('You already have an active group. End it (in the app) to create another.')
      else if (res.status === 403 && body?.reason === 'guest') setError('This needs an account. Sign in with one, or create one.')
      else setError(body?.error ?? 'Couldn’t create the group. Try again.')
    } catch {
      setError('No connection.')
    } finally {
      setBusy(false)
    }
  }


  const nearbySummary = !nearby ? 'Invite code only'
    : `${radius} m around the pin${askForCode && entryCode ? `, code ${entryCode}` : ''}`

  // One map for both jobs: where people can join from (only with nearby joining on) and the route, if there is one.
  const mapBlock = (
    <div>
      <div style={{ position: 'relative' }}>
        <JoinLocationPicker
          value={nearby ? point : null} radiusMeters={radius} onChange={setPoint}
          route={gpx ? gpx.coords : null} waypoints={gpx ? gpx.waypoints : null} placing={nearby}
        />
        {nearby && !point && <div style={mapHint}><span style={mapHintText}>Click the map to place the pin</span></div>}
      </div>
      {nearby ? (
        <div style={mapFoot}>
          <button type="button" className="cg-btn" style={secondaryButton} onClick={findMe} disabled={locating}>
            {locating ? 'Finding you…' : 'Use my location'}
          </button>
          <span style={{ ...note, margin: 0, flex: '1 1 220px' }}>
            Drag the pin to adjust. The yellow area is where people can join from
            {gpx ? '; the red line is your route' : ''}. GPS can be off by 10 to 50 m, so a wider range is easier to join from.
          </span>
        </div>
      ) : <p style={note}>The red line is your route.</p>}
      {locateFailed && <p style={warnText}>Couldn’t get your location. Click the map instead.</p>}
    </div>
  )

  if (created) {
    const adminPath = `/group/admin/${created.inviteCode}`
    const copy = (what: string, text: string) => { void navigator.clipboard?.writeText(text).then(() => setCopied(what)) }
    // The phone's invite message (InviteLink.shareMessage): the join link, the code, and a watch link.
    const shareMessage = `Join my DotWatcher session!

Tap to join in the app:
${window.location.origin}/join/${created.inviteCode}

Invite code: ${created.inviteCode}

Just want to watch?
${window.location.origin}/code/${created.watchCode ?? created.inviteCode}`
    // The device's share sheet where there is one; on a desktop browser without it, the message goes to the clipboard.
    const share = () => {
      if (navigator.share) {
        void navigator.share({ text: shareMessage }).catch(() => undefined)
      } else {
        copy('share', shareMessage)
      }
    }
    return (
      <Shell>
        <Sign title="Group created" sub={created.sessionName} />
        <div className="cg-grid">
          <div>
            <CodeLine
              first label="Invite code" value={created.inviteCode} copied={copied === 'invite'} onCopy={() => copy('invite', created.inviteCode)}
              onShare={share} shareLabel={copied === 'share' ? 'Invite copied' : 'Share'}
              note="Works from anywhere. Give it to the people who should join; they enter it in the app."
            />
            {madeEntryCode && (
              <CodeLine
                label="Entry code" value={madeEntryCode} copied={copied === 'entry'} onCopy={() => copy('entry', madeEntryCode)}
                note="Asked of people who join from the capture area (yellow circle). It only works there."
              />
            )}
            <div style={{ marginTop: 32, paddingTop: 24, borderTop: `1px solid ${RULE}`, maxWidth: 360 }}>
              <GroupTilePreview name={created.sessionName} />
            </div>
          </div>
          <aside className="cg-side" aria-label="Next">
            <div style={summaryBox}>
              <dl style={summaryList}>
                <SummaryRow term="Ends" value={endText(hours, created.endsAt ? new Date(Date.parse(created.endsAt) - hours * 3_600_000) : new Date())} />
                {routeResult && <SummaryRow term="Route" value={routeResult === 'uploaded' ? 'Uploaded' : 'Not uploaded'} />}
              </dl>
              {routeResult === 'failed' && <p style={warnText}>The group is made, but the route didn’t upload. Add it again in group admin.</p>}
              <a href={adminPath} style={{ ...createButton, textAlign: 'center', textDecoration: 'none' }}>Open group admin</a>
              <p style={note}>{routeResult === 'uploaded' ? 'See who has joined and add names.' : 'See who has joined, add names and upload a route.'}</p>
            </div>
          </aside>
        </div>
      </Shell>
    )
  }

  // Nothing to set until there's an account to make the group with.
  if (!session) {
    return (
      <Shell>
        <Sign title="New group" sub="Sign in to create a group." />
        <div style={doneBody}>
          <p style={note}>Use the same account you use in the app, or create one.</p>
          <button type="button" style={{ ...createButton, width: 'auto', padding: '14px 28px' }} onClick={() => setSignInOpen(true)}>Sign in</button>
        </div>
        {signInOpen && <SignInPanel serverUrl={serverUrl} onClose={() => setSignInOpen(false)} />}
      </Shell>
    )
  }

  const shownMissing = error ?? missing

  return (
    <Shell>
      <Sign
        title="New group"
        sub={<>Signed in as {session.user.displayName || session.user.username}. <button type="button" style={signLink} onClick={() => setSignInOpen(true)}>Switch account</button></>}
      />

      <form className="cg-grid" onSubmit={e => { void submit(e) }}>
        <div className="cg-main">
          <label style={fieldLabel} htmlFor="group-name">Group name</label>
          <input
            id="group-name" className="cg-input" style={{ ...field, fontSize: 18, padding: '14px 14px' }} value={name}
            maxLength={MAX_NAME} autoFocus placeholder="Saturday long run" onChange={e => setName(e.target.value)}
          />

          <Section title="Joining">
            <Switch on={nearby} onChange={setNearby} label="Let people nearby join" />
            <p style={note}>
              {nearby
                ? 'People near the pin (inside the capture area) can see this group and join with one tap. Everyone else joins with the invite code.'
                : 'Off: people join with an invite code. You’ll get it after creating the group.'}
            </p>
            {nearby && (
              <div style={subBlock}>
                <p style={fieldLabel}>Range</p>
                <Segmented
                  label="Range" value={radius} onChange={setRadius}
                  options={RANGES.map(m => ({ value: m, label: `${m} m` }))}
                />
                <div style={{ marginTop: 16 }}>{mapBlock}</div>
                <div style={{ marginTop: 24 }}>
                  <Switch
                    on={askForCode} label="Ask people nearby for a code"
                    onChange={on => { setAskForCode(on); if (on && entryCode === '') setEntryCode(generateEntryCode()) }}
                  />
                  {askForCode ? (
                    <>
                      <div style={codeRow}>
                        <input
                          className="cg-input" style={{ ...field, flex: 1, minWidth: 0, textTransform: 'uppercase', fontFamily: MONO, letterSpacing: 2 }}
                          value={entryCode} aria-label="Entry code" placeholder="Entry code" autoCapitalize="characters"
                          autoComplete="off" spellCheck={false} onChange={e => setEntryCode(cleanEntryCode(e.target.value))}
                        />
                        <button
                          type="button" className="cg-btn" style={reloadButton} title="Make another code" aria-label="Make another code"
                          onClick={() => setEntryCode(generateEntryCode())}
                        >
                          <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                            <path d="M21 12a9 9 0 1 1-2.64-6.36" />
                            <path d="M21 3v6h-6" />
                          </svg>
                        </button>
                      </div>
                      <p style={{ ...note, color: entryCode === '' || codeValid ? MUTED : ERROR }}>
                        4 to 8 letters or numbers. Only works inside the yellow area. Your invite code is separate and works anywhere.
                      </p>
                    </>
                  ) : <p style={note}>Off: anyone in the capture area (yellow circle) can join the group.</p>}
                </div>
              </div>
            )}
          </Section>

          <div style={routeRow}>
            <span style={routeLabel}>Route</span>
            <label className="cg-btn" style={routeButton}>
              {gpx ? 'Change GPX' : 'Choose GPX file'}
              <input
                type="file" accept=".gpx,application/gpx+xml,application/xml,text/xml" style={{ display: 'none' }}
                onChange={e => { void pickGpx(e.target.files?.[0]); e.target.value = '' }}
              />
            </label>
            {gpx ? (
              <>
                <span style={fileName}>{gpx.name}</span>
                <button type="button" className="cg-btn" style={removeLink} onClick={() => setGpx(null)}>Remove</button>
              </>
            ) : <span style={routeHint}>Optional. Drawn on the map; add or change it later in group admin.</span>}
          </div>
          {gpxError && <p style={errorText}>{gpxError}</p>}
          {/* With nearby joining off, the map has nothing to place, so it sits with the route it shows. */}
          {!nearby && gpx && <div style={{ marginTop: 16 }}>{mapBlock}</div>}

          <Section title="Who sees whom">
            <Cards label="Who sees whom" value={rule} onChange={setRule}>
              {RULES.map(r => ({
                value: r.value, name: r.name, picture: <RulePicture rule={r.value as RuleValue} />,
              }))}
            </Cards>
            <p style={{ ...note, fontSize: 15 }}>{ruleInfo.note}</p>
            <div style={pair}>
              <figure style={figure}><RulePicture rule={rule as RuleValue} /><figcaption style={caption}>A member sees</figcaption></figure>
              <figure style={figure}><RulePicture rule={rule as RuleValue} asOrganiser /><figcaption style={caption}>You see</figcaption></figure>
            </div>

            <p style={{ ...fieldLabel, marginTop: 28 }}>People are shown by</p>
            <Cards label="People are shown by" value={shownBy} onChange={setShownBy} narrow>
              {SHOWN_BY.map(sb => ({
                value: sb.value, name: sb.name, picture: sb.value === 'initials' ? <InitialsPicture /> : <NumberPicture />,
              }))}
            </Cards>
            <p style={note}>{shownByInfo.note}{shownBy === 'number' ? ' This can’t be changed once the group is made.' : ''}</p>

            <div style={{ marginTop: 24 }}>
              <Switch on={allowGuests} onChange={setAllowGuests} label="Let people without an account join" />
              <p style={note}>
                {allowGuests
                  ? `Anyone with the invite code can join, with just their ${shownBy === 'number' ? 'number' : 'initials'}. They only see this group.`
                  : 'Off: joining the group needs an account.'}
                {shownBy === 'number' ? ' In a group shown by number, this can’t be changed once the group is made.' : ''}
              </p>
            </div>
          </Section>

          <Section title="Timing and alerts">
            <p style={fieldLabel}>Ends after</p>
            <Segmented
              label="Ends after" value={hours} onChange={setHours}
              options={LENGTHS.map(l => ({ value: l.hours, label: l.label }))}
            />
            <p style={note}>Ends {endText(hours, new Date())}. {ruleInfo.afterEnd}</p>

            <div style={{ marginTop: 24 }}>
              <Switch on={alertOnJoin} onChange={setAlertOnJoin} label="Get a notification when someone joins" />
              <p style={note}>
                The notification goes to your phone, not this page, and only while you’re in the group and tracking in the app.
                {alertOnJoin && ' For example: “Aroha joined ' + (trimmed || 'your group') + '”. Several close together come as one.'}
              </p>
            </div>
          </Section>
        </div>

        <aside className="cg-side" aria-label="Summary">
          <div style={summaryBox}>
            <h2 style={summaryTitle}>Summary</h2>
            <GroupTilePreview name={trimmed} />
            <dl style={summaryList}>
              <SummaryRow term="Name" value={trimmed || '—'} />
              <SummaryRow term="Joining" value={nearbySummary} />
              <SummaryRow term="Route" value={gpx ? gpx.name : 'None'} />
              <SummaryRow term="Who sees whom" value={ruleInfo.name} />
              <SummaryRow term="Shown by" value={shownByInfo.name} />
              <SummaryRow term="Without an account" value={allowGuests ? 'Can join' : 'Can’t join'} />
              <SummaryRow term="Ends" value={endText(hours, new Date())} />
            </dl>
            <p style={{ ...note, marginTop: 16 }}>{ruleInfo.organiserSees}</p>
            {shownMissing && <p role="status" style={error ? errorText : warnText}>{shownMissing}</p>}
            <button type="submit" className="cg-create" style={{ ...createButton, opacity: missing || busy ? 0.5 : 1 }} disabled={!!missing || busy}>
              {busy ? 'Creating…' : 'Create group'}
            </button>
          </div>
        </aside>
      </form>
      {signInOpen && <SignInPanel serverUrl={serverUrl} onClose={() => setSignInOpen(false)} />}
    </Shell>
  )
}

// MARK: - Parts

function Shell({ children }: { children: ReactNode }) {
  return (
    <div style={scroller}>
      <style>{CSS}</style>
      <main style={page}>{children}</main>
    </div>
  )
}

/** The page's sign: navy with the orange band, as on the landing page. */
function Sign({ title, sub }: { title: string; sub: ReactNode }) {
  return (
    <header style={sign}>
      <h1 style={signTitle}>{title}</h1>
      <p style={signSub}>{sub}</p>
    </header>
  )
}

/** A run of related settings: a rule above, a heading, and room. No box, so nothing nests. */
function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section style={section}>
      <h2 style={sectionTitle}>{title}</h2>
      {children}
    </section>
  )
}

/**
 * The group's tile as it will look on the organiser's phone start screen (the 6x1 group sign in
 * ios/DotWatcher/DotWatcher/GroupsViews.swift, .ai/mockups/tile-library.html): orange with ink lettering, the people
 * icon, the name on one line, and a gear because it's theirs. Faded until there's a name, as on the phone's sheet.
 */
function GroupTilePreview({ name }: { name: string }) {
  return (
    <figure style={tileFigure}>
      <figcaption style={tileCaption}>How it appears on the start screen</figcaption>
      <div style={{ ...tile, opacity: name ? 1 : 0.55 }} role="img" aria-label={`Preview of the group's tile on your start screen: ${name || 'Saturday long run'}`}>
        <svg viewBox="0 0 58 48" width="23" height="19" fill="currentColor" aria-hidden="true" style={{ flex: 'none' }}>
          <circle cx="39" cy="15" r="9.5" />
          <path d="M33 46 V38 C33 31 37 28.5 42 28.5 C50 28.5 56 33.5 56 41 V44 Q56 46 54 46 Z" />
          <circle cx="21" cy="13" r="11.5" />
          <path d="M2 44 C2 33 10 27.5 21 27.5 C32 27.5 40 33 40 44 Q40 46 38 46 H4 Q2 46 2 44 Z" />
        </svg>
        <span style={tileName}>{name || 'Saturday long run'}</span>
        <svg viewBox="0 0 56 56" width="22" height="22" fill="currentColor" aria-hidden="true" style={{ flex: 'none' }}>
          <path fillRule="evenodd" d="M45.95 23.54 L52.41 23.94 L52.41 32.06 L45.95 32.46 L43.85 37.54 L48.14 42.39 L42.39 48.14 L37.54 43.85 L32.46 45.95 L32.06 52.41 L23.94 52.41 L23.54 45.95 L18.46 43.85 L13.61 48.14 L7.86 42.39 L12.15 37.54 L10.05 32.46 L3.59 32.06 L3.59 23.94 L10.05 23.54 L12.15 18.46 L7.86 13.61 L13.61 7.86 L18.46 12.15 L23.54 10.05 L23.94 3.59 L32.06 3.59 L32.46 10.05 L37.54 12.15 L42.39 7.86 L48.14 13.61 L43.85 18.46 Z M28 20 A8 8 0 1 0 28 36 A8 8 0 1 0 28 20 Z" />
        </svg>
      </div>
    </figure>
  )
}

function SummaryRow({ term, value }: { term: string; value: string }) {
  return (
    <div style={summaryRow}>
      <dt style={summaryTerm}>{term}</dt>
      <dd style={summaryValue}>{value}</dd>
    </div>
  )
}

function CodeLine({ label, value, note: help, copied, onCopy, onShare, shareLabel = 'Share', first = false }: {
  label: string; value: string; note: string; copied: boolean; onCopy: () => void; onShare?: () => void; shareLabel?: string; first?: boolean
}) {
  return (
    <div style={first ? undefined : { marginTop: 32, paddingTop: 24, borderTop: `1px solid ${RULE}` }}>
      <p style={fieldLabel}>{label}</p>
      <div style={codeLineRow}>
        <span style={codeBig}>{value}</span>
        <button type="button" className="cg-btn" style={secondaryButton} onClick={onCopy}>{copied ? 'Copied' : 'Copy'}</button>
        {onShare && <button type="button" className="cg-btn" style={secondaryButton} onClick={onShare}>{shareLabel}</button>}
      </div>
      <p style={note}>{help}</p>
    </div>
  )
}

/** An on/off setting, as a switch the phone's users know. */
function Switch({ on, onChange, label }: { on: boolean; onChange: (on: boolean) => void; label: string }) {
  return (
    <button type="button" role="switch" aria-checked={on} className="cg-btn" style={switchRow} onClick={() => onChange(!on)}>
      <span style={on ? trackOn : track} aria-hidden="true"><span style={on ? knobOn : knob} /></span>
      <span style={switchLabel}>{label}</span>
    </button>
  )
}

/** Arrow keys move the choice, and only the chosen one is a tab stop, as a radio group should. */
function moveChoice<T>(event: KeyboardEvent, values: T[], current: T, onChange: (value: T) => void) {
  const step = event.key === 'ArrowRight' || event.key === 'ArrowDown' ? 1 : event.key === 'ArrowLeft' || event.key === 'ArrowUp' ? -1 : 0
  if (!step) return
  event.preventDefault()
  const next = values[(values.indexOf(current) + step + values.length) % values.length]
  onChange(next)
  const group = event.currentTarget as HTMLElement
  window.requestAnimationFrame(() => group.querySelector<HTMLElement>('[aria-checked="true"]')?.focus())
}

/** A short list of choices as a row of pills, for numbers like hours and metres. */
function Segmented<T extends string | number>({ label, value, onChange, options }: {
  label: string; value: T; onChange: (value: T) => void; options: { value: T; label: string }[]
}) {
  return (
    <div role="radiogroup" aria-label={label} style={pills} onKeyDown={e => moveChoice(e, options.map(o => o.value), value, onChange)}>
      {options.map(o => (
        <button
          key={String(o.value)} type="button" role="radio" aria-checked={o.value === value} tabIndex={o.value === value ? 0 : -1}
          className="cg-btn" style={o.value === value ? pillOn : pill} onClick={() => onChange(o.value)}
        >{o.label}</button>
      ))}
    </div>
  )
}

/** Choices that are drawn: a picture over a name. */
function Cards({ label, value, onChange, children, narrow = false }: {
  label: string; value: string; onChange: (value: string) => void
  children: { value: string; name: string; picture: ReactNode }[]; narrow?: boolean
}) {
  return (
    <div
      role="radiogroup" aria-label={label} style={{ ...cards, maxWidth: narrow ? 320 : undefined }}
      onKeyDown={e => moveChoice(e, children.map(c => c.value), value, onChange)}
    >
      {children.map(c => (
        <button
          key={c.value} type="button" role="radio" aria-checked={c.value === value} tabIndex={c.value === value ? 0 : -1}
          className="cg-btn" style={c.value === value ? cardOn : card} onClick={() => onChange(c.value)}
        >
          {c.picture}
          <span style={cardName}>{c.name}</span>
        </button>
      ))}
    </div>
  )
}

// MARK: - Look (DESIGN.md, web: cream ground, navy sign with an orange band, Space Mono titles)

const NAVY = '#1F3350'
const SAND = '#F2EFE4'
const CREAM = '#F6F1E4'
const ORANGE = '#F28C28'
const MUTED = '#4A5568'
const RULE = 'rgba(31, 51, 80, .18)'
const ERROR = '#B91C1C'
const WARN = '#B35A00'
const MONO = '"Space Mono", ui-monospace, Menlo, monospace'

const CSS = `
@font-face { font-family: "Space Mono"; font-weight: 700; font-display: swap; src: url("/landing/fonts/space-mono-700-latin.woff2") format("woff2"); }
@font-face { font-family: "Space Mono"; font-weight: 400; font-display: swap; src: url("/landing/fonts/space-mono-400-latin.woff2") format("woff2"); }
.cg-grid { display: grid; grid-template-columns: minmax(0, 1fr); gap: 32px; margin-top: 32px; }
@media (min-width: 900px) {
  .cg-grid { grid-template-columns: minmax(0, 1fr) 320px; gap: 48px; align-items: start; }
  .cg-side { position: sticky; top: 24px; }
}
.cg-main input::placeholder { color: #6B7280; }
.cg-input:focus-visible, .cg-btn:focus-visible, .cg-create:focus-visible, a:focus-visible, button:focus-visible {
  outline: 3px solid ${ORANGE}; outline-offset: 2px;
}
.cg-btn:hover:not(:disabled) { background-color: #EFE8D6; }
.cg-create:hover:not(:disabled) { background-color: #2B4468; }
@media (prefers-reduced-motion: no-preference) {
  .cg-btn, .cg-create { transition: background-color .15s ease-out, border-color .15s ease-out; }
}
`

const scroller: CSSProperties = { height: '100%', overflowY: 'auto', WebkitOverflowScrolling: 'touch', background: CREAM }
const page: CSSProperties = {
  maxWidth: 1000, margin: '0 auto', padding: '32px 16px 80px', boxSizing: 'border-box', color: NAVY,
  fontFamily: '-apple-system, BlinkMacSystemFont, "SF Pro Text", system-ui, sans-serif',
}
const sign: CSSProperties = { background: NAVY, color: SAND, borderTop: `12px solid ${ORANGE}`, padding: '20px 24px 20px' }
const signTitle: CSSProperties = { margin: 0, fontFamily: MONO, fontWeight: 700, fontSize: 28, lineHeight: 1.1 }
const signSub: CSSProperties = { margin: '8px 0 0', fontSize: 15, lineHeight: 1.4, color: SAND, overflowWrap: 'anywhere' }
const signLink: CSSProperties = { background: 'none', border: 'none', padding: 0, color: SAND, fontFamily: 'inherit', fontSize: 'inherit', textDecoration: 'underline', textUnderlineOffset: 3, cursor: 'pointer' }
const doneBody: CSSProperties = { maxWidth: 560, marginTop: 8 }

const section: CSSProperties = { marginTop: 40, paddingTop: 24, borderTop: `1px solid ${RULE}` }
const sectionTitle: CSSProperties = { margin: '0 0 16px', fontFamily: MONO, fontWeight: 700, fontSize: 18, lineHeight: 1.2 }
const subBlock: CSSProperties = { marginTop: 20 }
const fieldLabel: CSSProperties = { display: 'block', margin: '0 0 8px', fontSize: 15, fontWeight: 700 }
const note: CSSProperties = { margin: '8px 0 0', fontSize: 14, lineHeight: 1.5, color: MUTED, maxWidth: '65ch' }
const field: CSSProperties = {
  display: 'block', width: '100%', boxSizing: 'border-box', padding: '12px 14px', fontSize: 16, color: NAVY,
  border: `1px solid rgba(31, 51, 80, .4)`, borderRadius: 10, background: '#fff',
}
const errorText: CSSProperties = { margin: '12px 0 0', color: ERROR, fontWeight: 600, fontSize: 14 }
const warnText: CSSProperties = { margin: '12px 0 0', color: WARN, fontWeight: 600, fontSize: 14 }

const pills: CSSProperties = { display: 'flex', flexWrap: 'wrap', gap: 8 }
const pill: CSSProperties = {
  minHeight: 44, padding: '0 18px', fontSize: 15, fontWeight: 600, color: NAVY, background: '#fff',
  border: '1.5px solid rgba(31, 51, 80, .4)', borderRadius: 999, cursor: 'pointer', fontFamily: 'inherit',
}
const pillOn: CSSProperties = { ...pill, color: SAND, background: NAVY, border: `1.5px solid ${NAVY}`, fontWeight: 700 }

const cards: CSSProperties = { display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(0, 1fr))', gap: 10 }
const card: CSSProperties = {
  minWidth: 0, display: 'flex', flexDirection: 'column', gap: 8, padding: 6, color: NAVY, background: '#fff',
  border: '1.5px solid rgba(31, 51, 80, .3)', borderRadius: 12, cursor: 'pointer', fontFamily: 'inherit', justifyContent: 'center',
}
const cardOn: CSSProperties = { ...card, border: `3px solid ${NAVY}`, padding: 4.5 }
const cardName: CSSProperties = { fontSize: 14, fontWeight: 700, textAlign: 'center', paddingBottom: 4 }
const pair: CSSProperties = { display: 'grid', gridTemplateColumns: 'repeat(2, minmax(0, 1fr))', gap: 16, marginTop: 16 }
const figure: CSSProperties = { margin: 0, textAlign: 'center' }
const caption: CSSProperties = { marginTop: 6, fontSize: 13, color: MUTED }

const switchRow: CSSProperties = {
  display: 'flex', alignItems: 'center', gap: 12, minHeight: 44, padding: '4px 8px 4px 0', background: 'none', border: 'none',
  borderRadius: 10, cursor: 'pointer', fontFamily: 'inherit', color: NAVY, textAlign: 'left',
}
const track: CSSProperties = { flex: 'none', width: 46, height: 28, borderRadius: 999, background: '#8A93A3', position: 'relative' }
const trackOn: CSSProperties = { ...track, background: NAVY }
const knob: CSSProperties = { position: 'absolute', top: 3, left: 3, width: 22, height: 22, borderRadius: '50%', background: '#fff', boxShadow: '0 1px 3px rgba(0,0,0,.3)' }
const knobOn: CSSProperties = { ...knob, left: 21 }
const switchLabel: CSSProperties = { fontSize: 16, fontWeight: 700 }

const mapHint: CSSProperties = { position: 'absolute', inset: 0, display: 'flex', alignItems: 'flex-start', justifyContent: 'center', padding: 12, pointerEvents: 'none' }
const mapHintText: CSSProperties = { background: NAVY, color: SAND, fontSize: 14, fontWeight: 600, padding: '8px 14px', borderRadius: 999, boxShadow: '0 2px 8px rgba(0,0,0,.25)' }
const mapFoot: CSSProperties = { display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: 12, marginTop: 12 }
const secondaryButton: CSSProperties = {
  minHeight: 44, padding: '0 18px', fontSize: 15, fontWeight: 600, color: NAVY, background: '#fff',
  border: '1.5px solid rgba(31, 51, 80, .4)', borderRadius: 10, cursor: 'pointer', fontFamily: 'inherit',
}
const codeRow: CSSProperties = { display: 'flex', gap: 8, marginTop: 12, maxWidth: 360 }
const reloadButton: CSSProperties = {
  flex: 'none', width: 48, display: 'flex', alignItems: 'center', justifyContent: 'center', color: NAVY, background: '#fff',
  border: '1.5px solid rgba(31, 51, 80, .4)', borderRadius: 10, cursor: 'pointer',
}

const summaryBox: CSSProperties = { background: '#fff', border: `1px solid ${RULE}`, borderRadius: 12, padding: 20 }
const summaryTitle: CSSProperties = { margin: '0 0 12px', fontFamily: MONO, fontWeight: 700, fontSize: 16 }
const tileFigure: CSSProperties = { margin: '0 0 16px' }
const tileCaption: CSSProperties = { margin: '0 0 6px', fontSize: 13, color: MUTED }
const tile: CSSProperties = {
  display: 'flex', alignItems: 'center', gap: 12, height: 56, padding: '0 14px', boxSizing: 'border-box',
  background: ORANGE, color: '#1F2A3D',
}
const tileName: CSSProperties = {
  flex: 1, minWidth: 0, fontFamily: MONO, fontSize: 18, lineHeight: 1.2, whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis',
}
const routeRow: CSSProperties = {
  display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: '4px 12px', marginTop: 28, paddingTop: 12, borderTop: `1px solid ${RULE}`,
}
const routeLabel: CSSProperties = { fontFamily: MONO, fontWeight: 700, fontSize: 18 }
const routeButton: CSSProperties = {
  display: 'inline-flex', alignItems: 'center', minHeight: 40, padding: '0 14px', fontSize: 14, fontWeight: 600, color: NAVY,
  background: '#fff', border: '1.5px solid rgba(31, 51, 80, .4)', borderRadius: 10, cursor: 'pointer',
}
const routeHint: CSSProperties = { fontSize: 13, color: MUTED, flex: '1 1 220px' }
const fileName: CSSProperties = { fontSize: 14, fontWeight: 600, overflowWrap: 'anywhere' }
const removeLink: CSSProperties = { background: 'none', border: 'none', padding: '8px 4px', color: ERROR, fontSize: 14, fontWeight: 600, cursor: 'pointer', textDecoration: 'underline', fontFamily: 'inherit' }
const summaryList: CSSProperties = { margin: 0 }
const summaryRow: CSSProperties = { display: 'flex', justifyContent: 'space-between', gap: 16, padding: '8px 0', borderTop: `1px solid ${RULE}` }
const summaryTerm: CSSProperties = { fontSize: 14, color: MUTED, flex: 'none' }
const summaryValue: CSSProperties = { margin: 0, fontSize: 14, fontWeight: 700, textAlign: 'right', overflowWrap: 'anywhere' }
const createButton: CSSProperties = {
  display: 'block', width: '100%', boxSizing: 'border-box', marginTop: 16, minHeight: 52, padding: '14px 20px', fontSize: 17, fontWeight: 800,
  color: SAND, background: NAVY, border: 'none', borderRadius: 10, cursor: 'pointer', fontFamily: 'inherit',
}
const codeLineRow: CSSProperties = { display: 'flex', alignItems: 'center', gap: 16, flexWrap: 'wrap' }
const codeBig: CSSProperties = { fontFamily: MONO, fontWeight: 700, fontSize: 40, letterSpacing: 4, lineHeight: 1.1 }
