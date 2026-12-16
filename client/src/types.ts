export interface RunnerPosition {
  runnerName: string
  latitude: number
  longitude: number
  heading: number | null
  timestamp: string
  // Self-reported: when this runner's device expects to post next, at its current cadence
  // (normal or a slower one, e.g. satellite). Absent for older clients, the demo runner, or
  // recordings from before 2026-08-12 (when this started persisting to Postgres — see
  // server/Stores/SessionStore.cs AddPosition). See .ai/plans/POST-nextExpectedAt.md.
  nextExpectedAt?: string | null
  // Self-reported NWPath.isUltraConstrained at capture time — see server/Models/LocationUpdate.cs
  // for why this isn't called isSatellite. False (not absent) for older clients, the demo runner,
  // or recordings from before 2026-08-12, since the server itself defaults it the same way.
  isUltraConstrained?: boolean
  // Self-reported UIDevice.batteryLevel (0-100) at capture time. Absent means unknown — battery
  // monitoring disabled, an older client/Android (neither sends this yet), or a recording from
  // before this field existed — never a stand-in for a dead battery. See
  // .ai/plans/battery-level-reporting.md.
  batteryLevel?: number | null
  // A group's watch page (.ai/plans/scan-and-run.md): set when the group shows people by number, so the runner is
  // drawn as a small dot with this number on a tag. Absent otherwise and from older servers.
  raceNumber?: string | null
  // A group's watch page under No names: a dot with no name. runnerName is then a stand-in key.
  noName?: boolean
}
