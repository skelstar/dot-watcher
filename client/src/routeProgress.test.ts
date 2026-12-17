import assert from 'node:assert/strict'
import test from 'node:test'
import { indexRoute, kilometres, progressAlongRoute } from './routeProgress.ts'

// A route heading due north along longitude 174, one degree of latitude per leg's tenth: about 11 km per 0.1 degree.
const route = indexRoute([[174, -41.3], [174, -41.2], [174, -41.1]])

test('someone further north is further along', () => {
  const near = progressAlongRoute(route, 174, -41.25)!
  const far = progressAlongRoute(route, 174, -41.15)!
  assert.ok(far > near)
})

test('the start is 0 and the end is the whole route', () => {
  assert.equal(Math.round(progressAlongRoute(route, 174, -41.3)!), 0)
  assert.equal(Math.round(progressAlongRoute(route, 174, -41.1)!), Math.round(route.cumulative[2]))
})

test('someone off to the side counts as the nearest point on the route', () => {
  const onRoute = progressAlongRoute(route, 174, -41.25)!
  const beside = progressAlongRoute(route, 174.01, -41.25)!
  assert.ok(Math.abs(onRoute - beside) < 50)
})

test('before the start and past the end clamp to the ends', () => {
  assert.equal(Math.round(progressAlongRoute(route, 174, -41.5)!), 0)
  assert.equal(Math.round(progressAlongRoute(route, 174, -40.9)!), Math.round(route.cumulative[2]))
})

test('a route of fewer than two points has no progress', () => {
  assert.equal(progressAlongRoute(indexRoute([[174, -41]]), 174, -41), null)
})

test('distances read as kilometres to one decimal place', () => {
  assert.equal(kilometres(0), '0.0 km')
  assert.equal(kilometres(12_449), '12.4 km')
  assert.equal(kilometres(42_195), '42.2 km')
})
