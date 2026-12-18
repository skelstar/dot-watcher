import { useCallback, useEffect, useState } from 'react'
import { apiHeaders } from './apiHeaders'
import { parseGpxCoordinates } from './gpx.ts'
import { NO_GROUP, TYPE_CODE, buildInstructions, parseCount, formatPace, parsePace, routeLengthMeters, routeShape, type BotFormValues } from './botForm.ts'
import './BotsTab.css'

// The admin Bots tab (see .ai/plans/bot-dot-army.md): send a robot runner into a group. The server only relays to the
// bot service (Controllers/AdminBotsController.cs), which joins the group as a guest and walks the GPX route. A group
// must allow guests (the Groups tab) and the "Join without an account" switch must be on.

interface AdminGroup {
  sessionId: string
  sessionName: string
  inviteCode: string
  status: 'active' | 'expired' | 'ended'
  allowGuests?: boolean
  shownBy?: string
}

interface BotInfo {
  botId: string
  status: string
  detail: string
  startAt: string
  endsAt: string
}

type BotList = { configured: boolean; bots: BotInfo[] } | 'loading' | { error: string }

const EMPTY: BotFormValues = {
  inviteCode: '', joinCode: '', initials: '', raceNumber: '', name: '', pace: '6:00', spreadPct: '5',
  startInMinutes: '', count: '', staggerSeconds: '5', endStillSeconds: '120', gpx: '',
}

const OVER = new Set(['Finished', 'Stopped', 'Failed'])
const TONE: Record<string, string> = { Running: 'is-live', Standing: 'is-live', Waiting: 'is-pending', Joining: 'is-pending', Failed: 'is-failed' }

// The service lists a bot by its ID only, so what was sent is remembered in this browser tab to label its row.
type BotLabel = { mark: string; name: string; group: string }
const LABELS_KEY = 'dw-bot-labels'
function readLabels(): Record<string, BotLabel> {
  try { return JSON.parse(sessionStorage.getItem(LABELS_KEY) ?? '{}') as Record<string, BotLabel> } catch { return {} }
}

const clock = (at: number | string) => new Date(at).toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' })

export default function BotsTab({ serverUrl, token }: { serverUrl: string; token: string }) {
  const headers = useCallback(() => apiHeaders(token, 'web-admin'), [token])
  const [groups, setGroups] = useState<AdminGroup[]>([])
  const [bots, setBots] = useState<BotList>('loading')
  const [form, setForm] = useState<BotFormValues>(EMPTY)
  const [route, setRoute] = useState<{ file: string; km: number; shape: ReturnType<typeof routeShape> } | null>(null)
  const [dragging, setDragging] = useState(false)
  const [labels, setLabels] = useState(readLabels)
  const [message, setMessage] = useState<{ ok: boolean; text: string } | null>(null)
  const [sending, setSending] = useState(false)

  const loadBots = useCallback(async () => {
    try {
      const res = await fetch(`${serverUrl}/admin/bots`, { headers: headers() })
      if (!res.ok) { setBots({ error: `HTTP ${res.status}` }); return }
      setBots(await res.json() as { configured: boolean; bots: BotInfo[] })
    } catch (e) {
      setBots({ error: e instanceof Error ? e.message : String(e) })
    }
  }, [serverUrl, headers])

  useEffect(() => {
    void loadBots()
    const timer = window.setInterval(() => void loadBots(), 10_000)
    return () => window.clearInterval(timer)
  }, [loadBots])

  useEffect(() => {
    void (async () => {
      try {
        const res = await fetch(`${serverUrl}/admin/groups`, { headers: headers() })
        if (res.ok) setGroups((await res.json() as AdminGroup[]).filter(g => g.status === 'active' && g.allowGuests))
      } catch { /* the form just has no groups to pick */ }
    })()
  }, [serverUrl, headers])

  const group = groups.find(g => g.inviteCode === form.inviteCode)
  const byNumber = group?.shownBy === 'number'
  const noGroup = form.inviteCode === NO_GROUP
  const typeCode = form.inviteCode === TYPE_CODE
  const set = (patch: Partial<BotFormValues>) => {
    setMessage(null)
    setForm(f => ({ ...f, ...patch }))
  }

  async function chooseFile(file: File | undefined) {
    setMessage(null)
    if (!file) return
    try {
      const text = await file.text()
      const points = parseGpxCoordinates(text)
      if (points.length < 2) throw new Error('That GPX has no track points.')
      set({ gpx: text })
      setRoute({ file: file.name, km: routeLengthMeters(points) / 1000, shape: routeShape(points) })
    } catch (e) {
      set({ gpx: '' })
      setRoute(null)
      setMessage({ ok: false, text: e instanceof Error ? e.message : String(e) })
    }
  }

  async function send() {
    const built = buildInstructions(form, `admin-${Math.random().toString(36).slice(2, 10)}`, new Date())
    if (!built.ok) { setMessage({ ok: false, text: built.error }); return }
    setSending(true)
    setMessage(null)
    let sent = 0
    let next = labels
    try {
      // One at a time, so a refusal (a full service, a wrong code) stops the rest instead of repeating.
      for (const body of built.bodies) {
        const res = await fetch(`${serverUrl}/admin/bots`, {
          method: 'POST',
          headers: { ...headers(), 'Content-Type': 'application/json' },
          body: JSON.stringify(body),
        })
        if (!res.ok) {
          const reason = await res.json().then((j: { error?: string }) => j.error).catch(() => undefined)
          const why = reason ?? `The server said HTTP ${res.status}.`
          setMessage({ ok: false, text: built.bodies.length > 1 ? `Sent ${sent} of ${built.bodies.length}. ${why}` : why })
          return
        }
        sent++
        next = {
          ...next,
          [body.botId as string]: {
            mark: String(body.initials ?? body.raceNumber ?? ''),
            name: noGroup ? 'Nearby bot' : String(body.name ?? ''),
            group: group?.sessionName ?? '',
          },
        }
      }
      setMessage({ ok: true, text: sent > 1 ? `Sent ${sent} bots. Each joins a minute before its start time.` : 'Sent. The bot joins a minute before its start time.' })
    } catch (e) {
      setMessage({ ok: false, text: `${sent > 0 ? `Sent ${sent} of ${built.bodies.length}. ` : ''}${e instanceof Error ? e.message : String(e)}` })
    } finally {
      if (sent > 0) {
        setLabels(next)
        sessionStorage.setItem(LABELS_KEY, JSON.stringify(next))
        void loadBots()
      }
      setSending(false)
    }
  }

  async function stop(botId: string) {
    await fetch(`${serverUrl}/admin/bots/${encodeURIComponent(botId)}`, { method: 'DELETE', headers: headers() })
    void loadBots()
  }

  const pace = parsePace(form.pace)
  const minutes = route && pace !== null ? Math.round((route.km * pace) / 60) : null
  const configured = typeof bots === 'object' && 'configured' in bots ? bots.configured : true
  const mark = ((byNumber || (typeCode && !form.initials.trim())) ? form.raceNumber : form.initials.toUpperCase()).trim()

  // What pressing Send will do, said once the form has enough to say it.
  const startIn = Number(form.startInMinutes || 0)
  const howMany = parseCount(form.count) ?? 1
  const stagger = Number(form.staggerSeconds || 0)
  const who = noGroup ? (howMany > 1 ? `${howMany} bots appear nearby` : 'A bot appears nearby') : typeCode && form.joinCode.trim() && mark ? `${howMany > 1 ? `${howMany} bots join` : `${mark} joins`} group ${form.joinCode.trim().toUpperCase()}` : group && mark ? `${howMany > 1 ? `${howMany} bots join` : `${mark} joins`} ${group.sessionName}` : ''
  const summary = who && minutes !== null && Number.isFinite(startIn)
    ? `${who}, ${startIn > 0 ? `starts at ${clock(Date.now() + startIn * 60_000)}` : 'starts now'}`
      + `${howMany > 1 ? `, one every ${stagger} s,` : ''}`
      + ` and reaches the end at about ${clock(Date.now() + (startIn + minutes + (howMany - 1) * stagger / 60) * 60_000)}.`
    : 'Pick a group or “No group”, and choose a route.'

  return (
    <div className="bots">
      <h2>Bots 🤖</h2>
      <p className="bots-intro">
        Send a robot runner into a group. <u>It joins as a guest</u>, walks the route at its pace, stands still at the end,
        then goes. The group needs “Allow guests” (Groups tab) and the “Join without an account” switch must be on.
        The server deletes a bot soon after it stops. With no group it only tracks: accounts with “See bots” (Users
        tab) see it as a person nearby.
      </p>

      {!configured && (
        <p className="bots-alert">The bot service isn't set up on this server (Bots:ServiceUrl and Bots:ServiceToken), so nothing can be sent.</p>
      )}

      <div className="bots-composer">
        <div className="bots-body">
          <div className="bots-fields">
            <fieldset>
              <legend>Who joins</legend>
              <div className="bots-row">
                <label className="bots-field bots-wide">
                  <span>Group (allows guests)</span>
                  <span className="bots-control">
                    <select value={form.inviteCode} onChange={e => set({ inviteCode: e.target.value })}>
                      <option value="">Choose…</option>
                      <option value={NO_GROUP}>No group (appears as a person nearby)</option>
                      <option value={TYPE_CODE}>Type an invite code…</option>
                      {groups.map(g => (
                        <option key={g.sessionId} value={g.inviteCode}>{g.sessionName} ({g.inviteCode})</option>
                      ))}
                    </select>
                  </span>
                </label>
                {typeCode && (
                  <label className="bots-field bots-wide">
                    <span>Invite code</span>
                    <span className="bots-control">
                      <input value={form.joinCode} maxLength={20} onChange={e => set({ joinCode: e.target.value })} placeholder="ABC123" />
                    </span>
                  </label>
                )}
                {!noGroup && (<>
                  {typeCode ? (
                    <>
                      <label className="bots-field bots-wide">
                        <span>Initials (1 or 2 letters)</span>
                        <span className="bots-control">
                          <input value={form.initials} maxLength={2} onChange={e => set({ initials: e.target.value })} placeholder="RJ" />
                        </span>
                      </label>
                      <label className="bots-field bots-wide">
                        <span>or race number</span>
                        <span className="bots-control">
                          <input value={form.raceNumber} onChange={e => set({ raceNumber: e.target.value })} placeholder="142" />
                        </span>
                      </label>
                    </>
                  ) : byNumber ? (
                    <label className="bots-field bots-wide">
                      <span>Race number</span>
                      <span className="bots-control">
                        <input value={form.raceNumber} onChange={e => set({ raceNumber: e.target.value })} placeholder="142" />
                      </span>
                    </label>
                  ) : (
                    <label className="bots-field bots-wide">
                      <span>Initials (1 or 2 letters)</span>
                      <span className="bots-control">
                        <input value={form.initials} maxLength={2} onChange={e => set({ initials: e.target.value })} placeholder="RJ" />
                      </span>
                    </label>
                  )}
                  <label className="bots-field bots-full">
                    <span>Name (optional, for the organiser's list)</span>
                    <span className="bots-control">
                      <input value={form.name} maxLength={40} onChange={e => set({ name: e.target.value })} />
                    </span>
                  </label>
                </>)}
              </div>
            </fieldset>

            <fieldset>
              <legend>How it moves</legend>
              <div className="bots-row">
                <NumberField label="Pace" unit="/km" value={form.pace} onChange={pace => set({ pace })} />
                <NumberField label="Pace spread" unit="%" value={form.spreadPct} onChange={spreadPct => set({ spreadPct })} />
                <NumberField label="Starts in" unit="min" placeholder="now" value={form.startInMinutes} onChange={startInMinutes => set({ startInMinutes })} />
                <NumberField label="How many" unit="bots" placeholder="1" value={form.count} onChange={count => set({ count })} />
                {howMany > 1 && <NumberField label="Stagger" unit="sec" value={form.staggerSeconds} onChange={staggerSeconds => set({ staggerSeconds })} />}
                <NumberField label="Still at end" unit="sec" value={form.endStillSeconds} onChange={endStillSeconds => set({ endStillSeconds })} />
              </div>
            </fieldset>
          </div>

          <label
            className={dragging ? 'bots-route is-over' : 'bots-route'}
            onDragOver={e => { e.preventDefault(); setDragging(true) }}
            onDragLeave={e => { if (!e.currentTarget.contains(e.relatedTarget as Node | null)) setDragging(false) }}
            onDrop={e => { e.preventDefault(); setDragging(false); void chooseFile(e.dataTransfer.files[0]) }}
          >
            <input
              type="file"
              accept=".gpx,application/gpx+xml,text/xml"
              aria-label="Route (GPX file)"
              onChange={e => { void chooseFile(e.target.files?.[0]); e.target.value = '' }}
            />
            {route ? (
              <>
                <div className="bots-route-map">
                  <svg viewBox={`0 0 ${route.shape.width} ${route.shape.height}`} preserveAspectRatio="xMidYMid meet" aria-hidden="true">
                    <path d={route.shape.d} fill="none" stroke="#2563eb" strokeWidth="3" strokeLinecap="round" strokeLinejoin="round" vectorEffect="non-scaling-stroke" />
                    {/* A zero-length line with a round cap stays a round dot at any scale. */}
                    <path d={`M${route.shape.start.join(' ')}h0`} stroke="#fff" strokeWidth="18" strokeLinecap="round" vectorEffect="non-scaling-stroke" />
                    <path d={`M${route.shape.start.join(' ')}h0`} stroke="#1e293b" strokeWidth="13" strokeLinecap="round" vectorEffect="non-scaling-stroke" />
                  </svg>
                </div>
                <div className="bots-route-foot">
                  <b>{route.km.toFixed(1)} km{minutes !== null ? `, about ${minutes} min at ${formatPace(pace!)}` : ''}</b>
                  <span>{route.file} · choose or drop another to replace it</span>
                </div>
              </>
            ) : (
              <div className="bots-route-empty">
                <b>Drop a GPX route here</b>
                <span>or click to choose a file</span>
              </div>
            )}
          </label>
        </div>

        <div className="bots-send">
          <p role="status" className={message ? (message.ok ? 'is-ok' : 'is-bad') : undefined}>{message?.text ?? summary}</p>
          <button className="bots-btn is-primary" type="button" disabled={sending || !configured} onClick={() => void send()}>
            {sending ? 'Sending…' : 'Create and send bot'}
          </button>
        </div>
      </div>

      <div className="bots-listhead">
        <h3>Bots on this server</h3>
        <button type="button" className="bots-btn" onClick={() => void loadBots()}>Refresh</button>
      </div>
      {bots === 'loading' && <p className="bots-empty">Loading…</p>}
      {typeof bots === 'object' && 'error' in bots && <p className="bots-alert">{bots.error}</p>}
      {typeof bots === 'object' && 'bots' in bots && (bots.bots.length === 0
        ? <p className="bots-empty">No bots. One you send shows here until the service forgets it.</p>
        : (
          <ul className="bots-list">
            {/* Newest start first; the id breaks a tie, so a batch lists its last bot on top. */}
            {[...bots.bots].sort((a, b) => Date.parse(b.startAt) - Date.parse(a.startAt) || b.botId.localeCompare(a.botId, undefined, { numeric: true })).map(b => {
              const label = labels[b.botId]
              const over = OVER.has(b.status)
              const from = Date.parse(b.startAt)
              const to = Date.parse(b.endsAt)
              const done = to > from ? Math.min(1, Math.max(0, (Date.now() - from) / (to - from))) : 0
              return (
                <li key={b.botId} className={over ? 'bots-item is-over' : 'bots-item'}>
                  <span className="bots-dot" aria-hidden="true">{label?.mark}</span>
                  <div className="bots-who">
                    <b>{label ? [label.name || label.mark, label.group].filter(Boolean).join(' in ') : b.botId}</b>
                    <span>{[label ? b.botId : '', b.detail].filter(Boolean).join(' · ')}</span>
                  </div>
                  <span className={`bots-status ${TONE[b.status] ?? ''}`}>{b.status}</span>
                  <div className="bots-when">
                    {over ? <span>Was due to end {clock(b.endsAt)}</span> : (
                      <>
                        <span>{Date.now() < from ? `Starts ${clock(from)}, ends ${clock(to)}` : `Ends ${clock(to)}`}</span>
                        <div className="bots-bar"><i style={{ width: `${done * 100}%` }} /></div>
                      </>
                    )}
                  </div>
                  {over ? <span /> : <button type="button" className="bots-btn" onClick={() => void stop(b.botId)}>Stop</button>}
                </li>
              )
            })}
          </ul>
        ))}
    </div>
  )
}

function NumberField({ label, unit, value, placeholder, onChange }: {
  label: string
  unit: string
  value: string
  placeholder?: string
  onChange: (value: string) => void
}) {
  return (
    <label className="bots-field">
      <span>{label}</span>
      <span className="bots-control">
        <input inputMode={unit === '/km' ? 'text' : 'decimal'} value={value} placeholder={placeholder} onChange={e => onChange(e.target.value)} />
        <i>{unit}</i>
      </span>
    </label>
  )
}
