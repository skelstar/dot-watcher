import { useEffect } from 'react'
// maplibre-gl has no default export (unlike mapbox-gl) — named imports only.
import { setWorkerUrl } from 'maplibre-gl'
// v6 no longer auto-detects its worker URL under a bundler (only plain CDN <script type=module>
// loading gets that for free) — without this, every vector/GeoJSON source hangs forever waiting
// on a worker that never starts: tile.json/style.json/sprite resolve fine (main thread), but zero
// .pbf tile requests ever fire and isSourceLoaded() stays false. `?worker&url` (not plain `?url`)
// is required so Vite emits the worker as a self-contained chunk — the raw dist file imports a
// sibling module that a plain `?url` copy wouldn't bring along. See
// https://maplibre.org/maplibre-gl-js/docs/guides/v5-to-v6-migration-guide/ and
// https://github.com/maplibre/maplibre-gl-js/issues/8018.
import maplibreWorkerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?worker&url'
import LegalPage, { type LegalPageKind } from './LegalPage.tsx'
import DeleteAccountPage from './DeleteAccountPage.tsx'
import AdminPanel from './AdminPanel.tsx'
import AdminRunReplayPage from './AdminRunReplayPage.tsx'
import RouteUploadPage from './RouteUploadPage.tsx'
import GroupAdminPage from './GroupAdminPage.tsx'
import CreateGroupPage from './CreateGroupPage.tsx'
import GroupReplayPage from './GroupReplayPage.tsx'
import LandingPage from './LandingPage.tsx'
import JoinPage from './JoinPage.tsx'
import CrewLinkPage from './CrewLinkPage.tsx'
import WatchPage from './WatchPage.tsx'
import SessionMapPage from './SessionMapPage.tsx'
import OrganiserPage from './OrganiserPage.tsx'
import ResetPasswordPage from './ResetPasswordPage.tsx'
import ConfirmEmailPage from './ConfirmEmailPage.tsx'

setWorkerUrl(maplibreWorkerUrl)

const SERVER_URL: string = import.meta.env.VITE_SERVER_URL ?? '/api'

interface RouteState {
  inviteCode: string | null
  joinCode: string | null
  crewCode: string | null
  // The secret of a casual watch link, /watch/{token}. Case-sensitive, so it is never upper-cased.
  watchToken: string | null
  legalPage: LegalPageKind | null
  isAdmin: boolean
  // /admin/go/{runId}: the admin replay of one Go (casual) run. Run ids are GUIDs, kept as given.
  adminGoRunId: string | null
  isLanding: boolean
  isDeleteAccount: boolean
  routeUploadSessionId: string | null
  // /organise/{sessionId}: a group's entrants, for its organiser or an admin (.ai/plans/scan-and-run.md, step 7).
  organiseSessionId: string | null
  // /group/admin/{inviteCode}: the organiser's page for one group (.ai/plans/group-admin.md).
  groupAdminCode: string | null
  // /group/create: make a group from a computer, as on the phone's New group sheet.
  isGroupCreate: boolean
  // /group/replay/{inviteCode}: the owner's replay of their group.
  groupReplayCode: string | null
  // /reset-password#token and /confirm-email#token: the links in the password reset and email confirmation emails
  // (.ai/plans/password-reset.md). The token is after the #, so it never reaches the server's logs.
  isResetPassword: boolean
  isConfirmEmail: boolean
}

// The only routes the app generates: '/' (landing), '/code/{code}', '/join/{code}' and '/crew/{code}' (shared
// via the iOS ShareLink; iOS claims /join as a universal link, so the web only shows a fallback;
// /crew/{code} is a crew-add link, which likewise only shows a fallback page with the code),
// plus /reset-password and /confirm-email (the links in the account emails), /admin (and /admin/go/{runId}, a Go run replay opened from it), the legal pages and /support (the App Store Support URL), /delete-account (linked from
// the Play Store listing's Data Safety section) and /route-upload/{sessionId} (opened by the iOS app with an upload token in the URL
// fragment). Watching is invite-code only — anything else falls back to the landing page.
function parseUrl(): RouteState {
  const parts = window.location.pathname.replace(/^\//, '').split('/')
  const norm = (s: string) => s.toUpperCase() || null
  const base = { inviteCode: null, joinCode: null, crewCode: null, watchToken: null, legalPage: null, isAdmin: false, adminGoRunId: null, isLanding: false, isDeleteAccount: false, routeUploadSessionId: null, organiseSessionId: null, groupAdminCode: null, groupReplayCode: null, isResetPassword: false, isConfirmEmail: false, isGroupCreate: false }
  if (parts[0] === 'group' && parts[1] === 'create') return { ...base, isGroupCreate: true }
  if (parts[0] === 'reset-password') return { ...base, isResetPassword: true }
  if (parts[0] === 'confirm-email') return { ...base, isConfirmEmail: true }
  if (parts[0] === 'group' && parts[1] === 'admin' && parts[2]) return { ...base, groupAdminCode: norm(parts[2]) }
  if (parts[0] === 'group' && parts[1] === 'replay' && parts[2]) return { ...base, groupReplayCode: norm(parts[2]) }
  if (parts[0] === 'admin' && parts[1] === 'go' && parts[2]) return { ...base, adminGoRunId: parts[2] }
  if (parts[0] === 'admin') return { ...base, isAdmin: true }
  if (parts[0] === 'privacy') return { ...base, legalPage: 'privacy' }
  if (parts[0] === 'terms') return { ...base, legalPage: 'terms' }
  if (parts[0] === 'support') return { ...base, legalPage: 'support' }
  if (parts[0] === 'delete-account') return { ...base, isDeleteAccount: true }
  if (parts[0] === 'route-upload' && parts[1]) return { ...base, routeUploadSessionId: parts[1] }
  if (parts[0] === 'organise' && parts[1]) return { ...base, organiseSessionId: parts[1] }
  if (parts[0] === 'join' && parts[1]) return { ...base, joinCode: norm(parts[1]) }
  if (parts[0] === 'crew' && parts[1]) return { ...base, crewCode: norm(parts[1]) }
  if (parts[0] === 'watch' && parts[1]) return { ...base, watchToken: parts[1] }
  if (parts[0] === 'code') return { ...base, inviteCode: norm(parts[1] ?? '') }
  return { ...base, isLanding: true }
}

export default function App() {
  const { inviteCode, joinCode, crewCode, watchToken, legalPage, isAdmin, adminGoRunId, isLanding, isDeleteAccount, routeUploadSessionId, organiseSessionId, groupAdminCode, groupReplayCode, isGroupCreate, isResetPassword, isConfirmEmail } = parseUrl()

  // Unknown paths (e.g. /log) fall back to the landing page below; rewrite the address bar to '/' so
  // they don't sit on a URL that means nothing.
  useEffect(() => {
    if (isLanding && window.location.pathname !== '/') {
      window.history.replaceState(null, '', `/${window.location.search}${window.location.hash}`)
    }
  }, [isLanding])

  if (isResetPassword) {
    return <ResetPasswordPage serverUrl={SERVER_URL} />
  }

  if (isConfirmEmail) {
    return <ConfirmEmailPage serverUrl={SERVER_URL} />
  }

  if (adminGoRunId) {
    return <AdminRunReplayPage serverUrl={SERVER_URL} runId={adminGoRunId} />
  }

  if (isAdmin) {
    return <AdminPanel serverUrl={SERVER_URL} />
  }

  if (isGroupCreate) {
    return <CreateGroupPage serverUrl={SERVER_URL} />
  }

  if (groupAdminCode) {
    return <GroupAdminPage serverUrl={SERVER_URL} inviteCode={groupAdminCode} />
  }

  if (groupReplayCode) {
    return <GroupReplayPage serverUrl={SERVER_URL} inviteCode={groupReplayCode} />
  }

  if (organiseSessionId) {
    return <OrganiserPage serverUrl={SERVER_URL} sessionId={organiseSessionId} />
  }

  if (routeUploadSessionId) {
    return <RouteUploadPage serverUrl={SERVER_URL} sessionId={routeUploadSessionId} />
  }

  if (watchToken) {
    return <WatchPage serverUrl={SERVER_URL} token={watchToken} />
  }

  if (crewCode) {
    return <CrewLinkPage code={crewCode} />
  }

  if (joinCode) {
    return <JoinPage code={joinCode} serverUrl={SERVER_URL} />
  }

  if (legalPage) {
    return <LegalPage kind={legalPage} />
  }

  if (isDeleteAccount) {
    return <DeleteAccountPage serverUrl={SERVER_URL} />
  }

  if (isLanding) {
    return <LandingPage />
  }

  return <SessionMapPage serverUrl={SERVER_URL} inviteCode={inviteCode} />
}
