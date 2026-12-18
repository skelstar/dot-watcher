import { test } from 'node:test'
import assert from 'node:assert/strict'
import { NO_GROUP, TYPE_CODE, buildInstruction, buildInstructions, botInitials, parseCount, formatPace, parsePace, routeLengthMeters, routeShape, type BotFormValues } from './botForm.ts'

const good: BotFormValues = {
  inviteCode: 'ABC123', joinCode: '', initials: 'rj', raceNumber: '', name: '', pace: '6:00', spreadPct: '5',
  startInMinutes: '10', count: '', staggerSeconds: '5', endStillSeconds: '120', gpx: '<gpx/>',
}
const now = new Date('2026-12-20T08:00:00Z')

test('pace is minutes:seconds or minutes per km', () => {
  assert.equal(parsePace('6:00'), 360)
  assert.equal(parsePace('5:30'), 330)
  assert.equal(parsePace('6'), 360)
  assert.equal(parsePace('5.5'), 330)
  assert.equal(parsePace('fast'), null)
  assert.equal(parsePace('6:75'), null)
  assert.equal(formatPace(330), '5:30')
})

test('a good form builds the instruction, with capital initials and a start time', () => {
  const built = buildInstruction(good, 'admin-1', now)
  if (!built.ok) throw new Error(built.error)
  assert.deepEqual(built.body, {
    botId: 'admin-1', type: 'route', joinCode: 'ABC123', initials: 'RJ', gpx: '<gpx/>',
    paceSecPerKm: 360, spreadPct: 5, startAt: '2026-12-20T08:10:00.000Z', endStillSeconds: 120,
  })
})

test('a race number can stand in for initials, and a name rides along', () => {
  const built = buildInstruction({ ...good, initials: '', raceNumber: '142', name: 'Robo Runner' }, 'a', now)
  if (!built.ok) throw new Error(built.error)
  assert.equal(built.body.raceNumber, '142')
  assert.equal(built.body.name, 'Robo Runner')
  assert.equal('initials' in built.body, false)
})

test('empty start means now, and empty spread means none', () => {
  const built = buildInstruction({ ...good, startInMinutes: '', spreadPct: '' }, 'a', now)
  if (!built.ok) throw new Error(built.error)
  assert.equal(built.body.startAt, '2026-12-20T08:00:00.000Z')
  assert.equal(built.body.spreadPct, 0)
})

test('mistakes are caught with a reason', () => {
  for (const [change, words] of [
    [{ inviteCode: '' }, 'group'],
    [{ initials: '', raceNumber: '' }, 'initials'],
    [{ initials: 'ABC' }, 'Initials'],
    [{ pace: '0:30' }, 'Pace'],
    [{ spreadPct: '80' }, 'Spread'],
    [{ startInMinutes: '-5' }, 'Start'],
    [{ endStillSeconds: '99999' }, 'still'],
    [{ gpx: ' ' }, 'GPX'],
  ] as const) {
    const built = buildInstruction({ ...good, ...change }, 'a', now)
    assert.equal(built.ok, false)
    assert.match(built.ok ? '' : built.error, new RegExp(words))
  }
})

test('route length is the sum of the legs', () => {
  // 0.009 degrees of latitude is about 1 km.
  const km = routeLengthMeters([[174, -41], [174, -41.0045], [174, -41.009]])
  assert.ok(km > 990 && km < 1010)
  assert.equal(routeLengthMeters([[174, -41]]), 0)
})

test('a bot with no group needs no initials and sends no join code', () => {
  const built = buildInstruction({ ...good, inviteCode: NO_GROUP, initials: '' }, 'admin-1', now)
  if (!built.ok) throw new Error(built.error)
  assert.equal('joinCode' in built.body, false)
  assert.equal('initials' in built.body, false)
})

test('the route shape fits a box 100 units on its longer side, north up', () => {
  const shape = routeShape([[0, 0], [0, 1], [0.5, 1]])
  assert.equal(shape.height, 100)
  assert.equal(Math.round(shape.width), 50)
  assert.deepEqual(shape.start, [0, 100])
  assert.ok(shape.d.startsWith('M0.00 100.00L0.00 0.00L'))
})

test('a typed invite code is used for a group that is not in the list', () => {
  const built = buildInstruction({ ...good, inviteCode: TYPE_CODE, joinCode: ' xyz789 ' }, 'a', now)
  if (!built.ok) throw new Error(built.error)
  assert.equal(built.body.joinCode, 'XYZ789')
  assert.equal(built.body.initials, 'RJ')
})

test('choosing to type a code needs a code', () => {
  const built = buildInstruction({ ...good, inviteCode: TYPE_CODE, joinCode: '  ' }, 'a', now)
  assert.equal(built.ok, false)
})

test('how many is 1 to 20, and blank means one', () => {
  assert.equal(parseCount(''), 1)
  assert.equal(parseCount('10'), 10)
  assert.equal(parseCount('0'), null)
  assert.equal(parseCount('21'), null)
  assert.equal(parseCount('x'), null)
})

test('initials run AA, AB … AZ, BA', () => {
  assert.equal(botInitials(0), 'AA')
  assert.equal(botInitials(1), 'AB')
  assert.equal(botInitials(26), 'BA')
})

test('one bot keeps its id and typed initials', () => {
  const built = buildInstructions({ ...good, count: '1' }, 'admin-1', now)
  if (!built.ok) throw new Error(built.error)
  assert.equal(built.bodies.length, 1)
  assert.equal(built.bodies[0].botId, 'admin-1')
  assert.equal(built.bodies[0].initials, 'RJ')
})

test('several bots get their own ids, initials and a start each stagger apart', () => {
  const built = buildInstructions({ ...good, count: '3', startInMinutes: '', name: 'Robo' }, 'admin-x', now)
  if (!built.ok) throw new Error(built.error)
  assert.deepEqual(built.bodies.map(b => b.botId), ['admin-x-1', 'admin-x-2', 'admin-x-3'])
  assert.deepEqual(built.bodies.map(b => b.initials), ['AA', 'AB', 'AC'])
  assert.deepEqual(built.bodies.map(b => b.name), ['Robo 1', 'Robo 2', 'Robo 3'])
  assert.deepEqual(built.bodies.map(b => b.startAt), [
    '2026-12-20T08:00:00.000Z', '2026-12-20T08:00:05.000Z', '2026-12-20T08:00:10.000Z',
  ])
})

test('race numbers count up from the one typed', () => {
  const built = buildInstructions({ ...good, count: '3', initials: '', raceNumber: '100' }, 'a', now)
  if (!built.ok) throw new Error(built.error)
  assert.deepEqual(built.bodies.map(b => b.raceNumber), ['100', '101', '102'])
  assert.equal('initials' in built.bodies[0], false)
})

test('several bots with no group need no identity', () => {
  const built = buildInstructions({ ...good, inviteCode: NO_GROUP, initials: '', count: '2', staggerSeconds: '0' }, 'a', now)
  if (!built.ok) throw new Error(built.error)
  assert.equal(built.bodies.length, 2)
  assert.equal('initials' in built.bodies[0], false)
  assert.equal(built.bodies[0].startAt, built.bodies[1].startAt)
})

test('bad counts, staggers and first numbers are refused', () => {
  assert.equal(buildInstructions({ ...good, count: '25' }, 'a', now).ok, false)
  assert.equal(buildInstructions({ ...good, count: '2', staggerSeconds: '-1' }, 'a', now).ok, false)
  assert.equal(buildInstructions({ ...good, count: '2', initials: '', raceNumber: 'A7' }, 'a', now).ok, false)
})
