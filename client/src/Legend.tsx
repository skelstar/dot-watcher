import { TrailIcon } from './TraceToggle.tsx'
import SatelliteDishIcon from './components/SatelliteDishIcon.tsx'
import { runnerColour } from './useRunnerMarkers.ts'
import { formatCountdownSeconds, formatShortTimeOfDay, type RunnerCountdown } from './useSessionTimelineLogic.ts'

interface Props {
  runners: string[]
  onRunnerClick: (name: string) => void
  onFitAll: () => void
  trailRunners?: Set<string>
  /** Shows a trail switch beside each runner when given. */
  onToggleTrail?: (name: string) => void
  /** What the trail shows, in the switch's tooltip. */
  trailHint?: string
  runnersWithGap?: Set<string>
  runnersSleeping?: Set<string>
  runnersWithGpsSignalLoss?: Set<string>
  runnersUltraConstrained?: Set<string>
  runnerBatteryStatus?: Map<string, 'low' | 'critical'>
  runnerCountdowns?: Map<string, RunnerCountdown>
  runnerLastSeenMs?: Map<string, number>
}

const COUNTDOWN_RING_SIZE = 18
const SATELLITE_ICON_SIZE = 18
const BATTERY_ICON_SIZE = 18

// Hand-drawn battery glyph (not sourced from an icon set, unlike SatelliteDishIcon) — a plain
// outline body plus terminal nub, per .ai/plans/battery-level-reporting.md. Deliberately not just
// two colors of the same glyph: 'critical' draws an exclamation mark inside the body rather than a
// charge bar, so the two states differ in shape, not only in color (this repo's "never color
// alone" rule — see the GPS signal-loss "!" badge below).
function BatteryIcon({ status }: { status: 'low' | 'critical' }) {
  const stroke = status === 'critical' ? '#dc2626' : '#92400e'
  return (
    <svg
      viewBox="0 0 24 24"
      width={BATTERY_ICON_SIZE}
      height={BATTERY_ICON_SIZE}
      fill="none"
      stroke={stroke}
      strokeWidth={2.0}
      strokeLinecap="round"
      strokeLinejoin="round"
      style={{ flexShrink: 0 }}
    >
      <rect x="2" y="6" width="18" height="12" rx="2" />
      <path d="M22 10v4" />
      {status === 'critical' ? (
        <>
          <path d="M10 9v4" />
          <path d="M10 16h.01" />
        </>
      ) : (
        <path d="M5 10v4" strokeWidth={4} />
      )}
    </svg>
  )
}

// Mirrors iOS's PostCountdownRing (PostCountdownRing.swift): a ring whose pie-slice fill grows
// clockwise from 12 o'clock as time elapses since the last post, emptying back to nothing the
// moment a fresh position (and next countdown) arrives. Built with conic-gradient rather than SVG
// arc math — "fraction of the circle filled" needs no path/trig here, just a CSS gradient. Paired
// with a plain numeric countdown alongside it (too small at 18px to fit text inside the ring itself).
function CountdownRing({ countdown }: { countdown: RunnerCountdown }) {
  const elapsedFraction = countdown.intervalMs > 0
    ? 1 - Math.max(0, Math.min(1, countdown.remainingMs / countdown.intervalMs))
    : 1
  const label = countdown.status === 'counting-down' ? formatCountdownSeconds(countdown.remainingMs) : 'now'
  return (
    <>
      <div
        style={{
          width: COUNTDOWN_RING_SIZE,
          height: COUNTDOWN_RING_SIZE,
          borderRadius: '50%',
          border: '1.5px solid #9ca3af',
          background: elapsedFraction <= 0
            ? 'transparent'
            : `conic-gradient(#6b7280 ${elapsedFraction * 360}deg, transparent ${elapsedFraction * 360}deg)`,
          flexShrink: 0,
        }}
      />
      <span style={countdownText}>{label}</span>
    </>
  )
}

export default function Legend({
  runners,
  onRunnerClick,
  onFitAll,
  trailRunners = new Set(),
  onToggleTrail,
  trailHint = 'last 30 minutes',
  runnersWithGap = new Set(),
  runnersSleeping = new Set(),
  runnersWithGpsSignalLoss = new Set(),
  runnersUltraConstrained = new Set(),
  runnerBatteryStatus = new Map(),
  runnerCountdowns = new Map(),
  runnerLastSeenMs = new Map(),
}: Props) {
  if (runners.length === 0) return null

  return (
    <div style={container}>
      {runners.map(name => {
        // Mirrors the map marker's own state precedence (see Arrow.tsx / useRunnerMarkers.ts):
        // a runner is exactly one of missing/sleeping/normal, with signal-loss and satellite as
        // separate overlays that can combine with any of them.
        const missing = runnersWithGap.has(name)
        const sleeping = !missing && runnersSleeping.has(name)
        const signalLoss = runnersWithGpsSignalLoss.has(name)
        // Independent of everything else here: NWPath.isUltraConstrained doesn't imply a slower
        // cadence (that's runnerCountdowns, driven by the runner's own nextExpectedAt) or vice
        // versa, so it renders as its own icon alongside whichever message/countdown is active
        // rather than competing for the single message slot below.
        const satellite = runnersUltraConstrained.has(name)
        // Independent overlay too, same reasoning as satellite above — a low/critical battery is
        // an unrelated fact from cadence, satellite state, or GPS signal, and can combine with any
        // of them.
        const battery = runnerBatteryStatus.get(name)
        // Countdown only ever shown for an actively-reporting, non-missing runner (per the plan:
        // "Only show the live countdown for actively-reporting runners") — a runner already
        // flagged missing shows that instead, not a stale/contradictory countdown alongside it.
        const countdown = !missing ? runnerCountdowns.get(name) : undefined
        // Countdown wins over GPS/sleeping when both apply: an adaptive (satellite-cadence)
        // countdown is the more actionable state, and a stationary runner's heading naturally
        // reads as GPS signal-loss (CoreLocation reports no course when not moving) — without
        // this, that false-positive "GPS" badge would permanently mask the countdown any time
        // the runner is standing still, which is exactly when someone wants to watch the
        // countdown to verify satellite mode is working.
        // Signal-loss gets the short "GPS" label rather than a full sentence — the "!" badge
        // beside it already carries the warning, so the text only needs to name what's wrong,
        // not restate that something is.
        const lastSeenMs = missing ? runnerLastSeenMs.get(name) : undefined
        const message = missing
          ? lastSeenMs !== undefined
            ? `Last: ${formatShortTimeOfDay(lastSeenMs)}`
            : 'Missing location'
          : countdown
          ? null
          : signalLoss
          ? 'GPS'
          : sleeping
          ? 'Sleeping'
          : null
        const tone: LabelTone = missing ? 'muted' : 'warning'
        const showCountdown = !message && countdown
        // message/countdown still fill the single message slot exclusively of each other, but
        // satellite is an independent overlay and can make the pill active on its own.
        const active = showCountdown || message || satellite || battery
        const title = showCountdown
          ? countdown.status === 'counting-down'
            ? `Next update in ${formatCountdownSeconds(countdown.remainingMs)}`
            : 'Update due any moment'
          : undefined

        // "Missing location"/"Sleeping" are long enough to size themselves; only the short
        // signal-loss label ("GPS") gets padded out to match the countdown pill's usual width.
        const trailingMinWidth = showCountdown || signalLoss ? PILL_CONTENT_MIN_WIDTH : undefined

        return (
          <div key={name} style={row}>
            {/* Dot plus whichever single trailing indicator applies (countdown ring+number, or a
                short status label) share one pill so they read as one unit and match widths. */}
            <div style={pill(active)} title={title}>
              <div
                style={dot(runnerColour(name), missing, sleeping)}
                onClick={() => onRunnerClick(name)}
              >
                {name}
              </div>
              {active && (
                <span style={trailingContent(trailingMinWidth)}>
                  {satellite && (
                    <span title="Reporting over a satellite connection" style={satelliteIconWrap}>
                      <SatelliteDishIcon size={SATELLITE_ICON_SIZE} />
                    </span>
                  )}
                  {battery && (
                    <span
                      title={battery === 'critical' ? 'Battery critical' : 'Battery low'}
                      style={batteryIconWrap(battery)}
                    >
                      <BatteryIcon status={battery} />
                    </span>
                  )}
                  {showCountdown && <CountdownRing countdown={countdown} />}
                  {message && (
                    <span style={issueLabel(tone)}>
                      {/* Same red "!" the map marker's own signal-loss badge uses (Arrow.tsx) —
                          inline here rather than a sentence, so the label reads as "⚠ GPS" not
                          prose. */}
                      {signalLoss && <span style={inlineWarningBadge}>!</span>}
                      {message}
                    </span>
                  )}
                </span>
              )}
            </div>
            {onToggleTrail && (
              <button
                type="button"
                style={trailBtn(trailRunners.has(name))}
                onClick={() => onToggleTrail(name)}
                aria-pressed={trailRunners.has(name)}
                aria-label={`${trailRunners.has(name) ? 'Hide' : 'Show'} trail for ${name}`}
                title={`${trailRunners.has(name) ? 'Hide' : 'Show'} trail (${trailHint})`}
              >
                <TrailIcon />
              </button>
            )}
          </div>
        )
      })}
      <button onClick={onFitAll} style={fitAllBtn} title="Fit all">⤢</button>
    </div>
  )
}

const container: React.CSSProperties = {
  position: 'absolute',
  top: 12,
  left: 12,
  // Leaves a gutter clear of MapLibre's top-right controls (account button, compass), which
  // would otherwise sit at the same right edge and visually/z-index-cover our own button.
  right: 56,
  maxHeight: 'calc(100vh - 24px)',
  overflowY: 'auto',
  display: 'flex',
  flexDirection: 'column',
  alignItems: 'flex-start',
  gap: 6,
  zIndex: 1,
  pointerEvents: 'auto',
}

const row: React.CSSProperties = {
  display: 'flex',
  alignItems: 'center',
  gap: 8,
}

// Minimum width for the pill's trailing content (countdown or status label) once it's active, so
// a short one ("GPS", "5s") and a longer one ("1:30") still land on close to the same overall
// pill width instead of each hugging its own text.
const PILL_CONTENT_MIN_WIDTH = 34

function trailingContent(minWidth: number | undefined): React.CSSProperties {
  return {
    display: 'flex',
    alignItems: 'center',
    gap: 4,
    minWidth,
  }
}

// Wraps the dot plus whichever trailing indicators apply (a satellite icon, plus at most one of
// countdown ring+number or a status label like "GPS"/"Sleeping") in one pill so they read as a
// unit. Only gets the translucent-white background/padding when something's actually showing —
// otherwise the dot sits bare, same as before this existed.
function pill(active: boolean | string | undefined): React.CSSProperties {
  return {
    display: 'flex',
    alignItems: 'center',
    gap: active ? 4 : 0,
    background: active ? 'rgba(255,255,255,0.6)' : 'transparent',
    borderRadius: 20,
    padding: active ? '1px 8px 1px 1px' : 0,
    boxShadow: active ? '0 1px 3px rgba(0,0,0,0.2)' : 'none',
  }
}

function dot(colour: string, missing: boolean, sleeping: boolean): React.CSSProperties {
  return {
    display: 'inline-flex',
    alignItems: 'center',
    justifyContent: 'center',
    minWidth: 32,
    height: 32,
    paddingInline: 6,
    borderRadius: 16,
    background: missing || sleeping ? '#ffffff' : colour,
    border: missing ? `2px dashed ${colour}` : `2px solid ${colour}`,
    boxShadow: '0 1px 3px rgba(0,0,0,0.35)',
    fontSize: 11,
    fontFamily: 'system-ui, sans-serif',
    fontWeight: 700,
    color: missing || sleeping ? colour : '#ffffff',
    whiteSpace: 'nowrap',
    cursor: 'pointer',
    pointerEvents: 'auto',
  }
}

// The runner's GPS-signal-loss warning — a small red "!" badge, inline just before "GPS" in the
// label. No longer duplicated on the dot's corner (previously signalLossBadge, since removed):
// one indicator in the pill is enough, and keeps the dot itself reading purely as "who".
const inlineWarningBadge: React.CSSProperties = {
  display: 'inline-flex',
  alignItems: 'center',
  justifyContent: 'center',
  width: 12,
  height: 12,
  borderRadius: '50%',
  background: '#dc2626',
  fontSize: 8,
  fontFamily: 'Arial, sans-serif',
  fontWeight: 700,
  color: '#ffffff',
  lineHeight: 1,
  marginRight: 4,
  flexShrink: 0,
}

// Bright yellow circle behind the dish glyph — the plain icon was getting lost against the
// pill's translucent-white background, so this gives it a high-contrast badge of its own.
const satelliteIconWrap: React.CSSProperties = {
  display: 'inline-flex',
  alignItems: 'center',
  justifyContent: 'center',
  flexShrink: 0,
  width: SATELLITE_ICON_SIZE + 8,
  height: SATELLITE_ICON_SIZE + 8,
  borderRadius: '50%',
  background: '#ffe88e',
}

// Same high-contrast circle-behind-glyph treatment as satelliteIconWrap, tinted by severity —
// secondary reinforcement only; the glyph itself (bar vs "!") is what actually distinguishes low
// from critical, per BatteryIcon's comment.
function batteryIconWrap(status: 'low' | 'critical'): React.CSSProperties {
  return {
    display: 'inline-flex',
    alignItems: 'center',
    justifyContent: 'center',
    flexShrink: 0,
    width: BATTERY_ICON_SIZE + 8,
    height: BATTERY_ICON_SIZE + 8,
    borderRadius: '50%',
    background: status === 'critical' ? '#fecaca' : '#fde68a',
  }
}

const countdownText: React.CSSProperties = {
  fontSize: '0.8rem',
  fontFamily: 'system-ui, sans-serif',
  fontWeight: 600,
  fontVariantNumeric: 'tabular-nums',
  color: '#0f172a',
  whiteSpace: 'nowrap',
}

type LabelTone = 'muted' | 'warning'

// Nested inside the shared pill (see `pill()`), which already supplies the background/shadow —
// this only needs its own type styling.
function issueLabel(tone: LabelTone): React.CSSProperties {
  return {
    display: 'inline-flex',
    alignItems: 'center',
    fontSize: '0.8rem',
    fontFamily: 'system-ui, sans-serif',
    fontWeight: 600,
    color: tone === 'warning' ? '#dc2626' : '#57606a',
    whiteSpace: 'nowrap',
  }
}

function trailBtn(on: boolean): React.CSSProperties {
  return {
    width: 28,
    height: 28,
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'center',
    background: on ? '#dbeafe' : '#fff',
    border: on ? '2px solid #2563eb' : 'none',
    borderRadius: 14,
    boxShadow: '0 1px 3px rgba(0,0,0,0.35)',
    cursor: 'pointer',
    padding: 0,
    flexShrink: 0,
    pointerEvents: 'auto',
  }
}

const fitAllBtn: React.CSSProperties = {
  width: 32,
  height: 32,
  display: 'flex',
  alignItems: 'center',
  justifyContent: 'center',
  background: '#fff',
  border: 'none',
  borderRadius: 16,
  boxShadow: '0 1px 3px rgba(0,0,0,0.35)',
  cursor: 'pointer',
  fontSize: '1.1rem',
  color: '#333',
  padding: 0,
  flexShrink: 0,
  pointerEvents: 'auto',
}
