import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import { MAX_WAYPOINTS, parseGpxWaypoints, waypointKind } from './gpx.ts'

// Shared with Android's GpxWaypointTest.kt.
const sample = (file: string) => readFileSync(new URL(`../../tests/gpx/${file}`, import.meta.url), 'utf8')

test('waypointKind follows the shared table', () => {
  const rows: { sym?: string; type?: string; kind: string }[] = JSON.parse(sample('kinds.json'))
  for (const row of rows) {
    assert.equal(waypointKind(row.sym ?? null, row.type ?? null), row.kind, JSON.stringify(row))
  }
})

test('reads a Garmin course, ignoring names inside extensions', () => {
  assert.deepEqual(parseGpxWaypoints(sample('garmin-course.gpx')), [
    { coordinate: [174.748, -41.251], kind: 'water', name: 'Johnsonville Park', description: null },
    { coordinate: [174.73, -41.27], kind: 'food', name: 'Gel 1', description: null },
    { coordinate: [174.721, -41.289], kind: 'aid', name: 'Makara Saddle', description: 'Doctor on site' },
  ])
})

test('reads a CalTopo export, with CDATA, entities and an empty description', () => {
  assert.deepEqual(parseGpxWaypoints(sample('caltopo.gpx')), [
    {
      coordinate: [174.7001, -41.3001],
      kind: 'other',
      name: 'Food & drink <hall>',
      description: 'Soup & toast\nOpen 9–5',
    },
    { coordinate: [174.7002, -41.3002], kind: 'water', name: 'Stream', description: null },
    { coordinate: [174.7003, -41.3003], kind: 'other', name: 'Lookout', description: null },
  ])
})

test('reads a hand-named file, whose names do not set the kind, skipping comments and bad coordinates', () => {
  assert.deepEqual(parseGpxWaypoints(sample('hand-named.gpx')), [
    { coordinate: [174.1001, -41.1001], kind: 'other', name: 'Aid Station 1 (water, food)', description: null },
    { coordinate: [174.1002, -41.1002], kind: 'other', name: 'Water at the school', description: null },
    { coordinate: [174.1003, -41.1003], kind: 'other', name: null, description: null },
  ])
})

test('a file with no waypoints gives none', () => {
  assert.deepEqual(parseGpxWaypoints('<gpx><trk><trkseg><trkpt lat="1" lon="2"/></trkseg></trk></gpx>'), [])
})

test('over the limit, aid, food and water are kept first', () => {
  const plain = '<wpt lat="1" lon="2"><name>Gate</name></wpt>'.repeat(MAX_WAYPOINTS)
  const waypoints = parseGpxWaypoints(`<gpx>${plain}<wpt lat="3" lon="4"><sym>Water</sym></wpt></gpx>`)

  assert.equal(waypoints.length, MAX_WAYPOINTS)
  assert.equal(waypoints[0].kind, 'water')
  assert.equal(waypoints[1].kind, 'other')
})
