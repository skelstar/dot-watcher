import assert from 'node:assert/strict'
import test, { beforeEach } from 'node:test'
import { addEmail, checkPasswordResetLink, completePasswordReset, confirmEmail, refreshAccount, requestPasswordReset } from './auth.ts'
import { AUTH_STORAGE_KEY, readSession, subscribe, writeSession, type AuthSession, type KeyValueStore } from './authStorage.ts'

// auth.ts reads the default store from globalThis.localStorage, so tests install a fake one there.
const data = new Map<string, string>()
const store: KeyValueStore = {
  getItem: key => data.get(key) ?? null,
  setItem: (key, value) => { data.set(key, value) },
  removeItem: key => { data.delete(key) },
}
Object.defineProperty(globalThis, 'localStorage', { value: store, configurable: true, writable: true })

beforeEach(() => { data.clear() })

const SERVER = 'https://example.test/api'

function session(user: Partial<AuthSession['user']> = {}): AuthSession {
  return {
    accessToken: 'tok-abc',
    expiresAt: '2999-01-01T00:00:00Z',
    user: { userId: 'u1', username: 'sam', displayName: 'SK', ...user },
  }
}

interface Call { url: string; init: RequestInit }

function fakeFetch(respond: () => Response | Promise<Response>): { fetchImpl: typeof fetch; calls: Call[] } {
  const calls: Call[] = []
  const fetchImpl = (async (url: string | URL | Request, init?: RequestInit) => {
    calls.push({ url: String(url), init: init ?? {} })
    return respond()
  }) as typeof fetch
  return { fetchImpl, calls }
}

const json = (status: number, body: unknown) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
const failingFetch = (async () => { throw new TypeError('offline') }) as typeof fetch

function header(call: Call, name: string): string | undefined {
  return (call.init.headers as Record<string, string>)[name]
}

test('requestPasswordReset posts the trimmed address and the page to come back to, with no sign-in', async () => {
  writeSession(session())
  const { fetchImpl, calls } = fakeFetch(() => new Response(null, { status: 202 }))

  const result = await requestPasswordReset(SERVER, ' sam@example.com ', '/code/ABC123', fetchImpl)

  assert.deepEqual(result, { ok: true })
  assert.equal(calls[0].url, `${SERVER}/auth/password-reset`)
  assert.deepEqual(JSON.parse(String(calls[0].init.body)), { email: 'sam@example.com', returnTo: '/code/ABC123' })
  assert.equal(header(calls[0], 'Authorization'), undefined)
})

test('requestPasswordReset: a 400 says to enter an address, a dead network says so, anything else is generic', async () => {
  assert.deepEqual(await requestPasswordReset(SERVER, 'x', null, fakeFetch(() => json(400, { error: 'x' })).fetchImpl),
    { ok: false, error: 'Enter a valid email address.' })
  const offline = await requestPasswordReset(SERVER, 'sam@example.com', null, failingFetch)
  assert.equal(offline.ok, false)
  assert.match((offline as { error: string }).error, /reach the server/)
  const broken = await requestPasswordReset(SERVER, 'sam@example.com', null, fakeFetch(() => json(500, {})).fetchImpl)
  assert.equal(broken.ok, false)
})

test('completePasswordReset stores the sign-in it gets back, without the returnTo, and passes returnTo on', async () => {
  const reply = { ...session(), returnTo: '/code/ABC123' }
  const { fetchImpl, calls } = fakeFetch(() => json(200, reply))

  const result = await completePasswordReset(SERVER, 'the-token', 'a-brand-new-password', fetchImpl)

  assert.equal(result.ok, true)
  assert.equal((result as { returnTo: string | null }).returnTo, '/code/ABC123')
  assert.equal(calls[0].url, `${SERVER}/auth/password-reset/complete`)
  assert.deepEqual(JSON.parse(String(calls[0].init.body)), { token: 'the-token', password: 'a-brand-new-password' })
  assert.deepEqual(readSession(), session())
  assert.equal(JSON.parse(data.get(AUTH_STORAGE_KEY)!).returnTo, undefined)
})

test('completePasswordReset: no returnTo gives null', async () => {
  const result = await completePasswordReset(SERVER, 't', 'a-brand-new-password', fakeFetch(() => json(200, { ...session(), returnTo: null })).fetchImpl)
  assert.equal(result.ok, true)
  assert.equal((result as { returnTo: string | null }).returnTo, null)
})

test('completePasswordReset: an expired link, a refused password and a dead network each have their own answer', async () => {
  const expired = await completePasswordReset(SERVER, 't', 'a-brand-new-password', fakeFetch(() => json(410, { reason: 'link_expired' })).fetchImpl)
  assert.equal(expired.ok === false && expired.reason, 'expired')

  const refused = await completePasswordReset(SERVER, 't', 'short', fakeFetch(() => json(400, { error: 'Password must be at least 8 characters.' })).fetchImpl)
  assert.deepEqual(refused, { ok: false, reason: 'rejected', error: 'Password must be at least 8 characters.' })

  const offline = await completePasswordReset(SERVER, 't', 'a-brand-new-password', failingFetch)
  assert.equal(offline.ok === false && offline.reason, 'failed')
  assert.equal(readSession(), null)
})

test('confirmEmail gives the address, and tells an expired link from a taken address', async () => {
  const { fetchImpl, calls } = fakeFetch(() => json(200, { confirmed: true, email: 'sam@example.com' }))
  assert.deepEqual(await confirmEmail(SERVER, 'tok', fetchImpl), { ok: true, email: 'sam@example.com' })
  assert.equal(calls[0].url, `${SERVER}/auth/confirm-email`)
  assert.deepEqual(JSON.parse(String(calls[0].init.body)), { token: 'tok' })
  assert.equal(header(calls[0], 'Authorization'), undefined)

  const expired = await confirmEmail(SERVER, 'tok', fakeFetch(() => json(410, {})).fetchImpl)
  assert.equal(expired.ok === false && expired.reason, 'expired')
  const taken = await confirmEmail(SERVER, 'tok', fakeFetch(() => json(409, { reason: 'email_taken' })).fetchImpl)
  assert.equal(taken.ok === false && taken.reason, 'taken')
  assert.equal((await confirmEmail(SERVER, 'tok', failingFetch)).ok, false)
})

test('addEmail needs a sign-in, then posts with the token', async () => {
  const { fetchImpl: neverCalled, calls: none } = fakeFetch(() => json(200, {}))
  assert.deepEqual(await addEmail(SERVER, 'sam@example.com', neverCalled), { ok: false, error: 'Sign in first.' })
  assert.equal(none.length, 0)

  writeSession(session())
  const { fetchImpl, calls } = fakeFetch(() => json(200, { email: 'sam@example.com', confirmed: false }))
  assert.deepEqual(await addEmail(SERVER, ' Sam@Example.com ', fetchImpl), { ok: true, email: 'sam@example.com', confirmed: false })
  assert.equal(calls[0].url, `${SERVER}/me/email`)
  assert.equal(header(calls[0], 'Authorization'), 'Bearer tok-abc')
  assert.deepEqual(JSON.parse(String(calls[0].init.body)), { email: 'Sam@Example.com' })
})

test('addEmail words each refusal', async () => {
  writeSession(session())
  const say = async (status: number, body: unknown) =>
    (await addEmail(SERVER, 'sam@example.com', fakeFetch(() => json(status, body)).fetchImpl) as { error: string }).error

  assert.equal(await say(400, {}), 'Enter a valid email address.')
  assert.equal(await say(401, {}), 'Your sign-in has expired. Sign in again.')
  assert.equal(await say(409, { reason: 'email_taken' }), 'Another account already uses that email address.')
  assert.equal(await say(409, { reason: 'email_already_set' }), 'This account already has a confirmed email.')
  assert.equal(await say(409, { reason: 'guest' }), 'Make an account first.')
  assert.equal(await say(429, {}), 'Too many emails. Try again later.')
  assert.match(await say(502, {}), /couldn't send the email/)
})

test('refreshAccount brings needsEmail and the address up to date, and only writes when they changed', async () => {
  writeSession(session({ needsEmail: true, email: 'sam@example.com' }))
  let writes = 0
  const unsubscribe = subscribe(() => { writes += 1 })

  // Confirmed in another browser: needsEmail is gone from the reply.
  await refreshAccount(SERVER, fakeFetch(() => json(200, { userId: 'u1', username: 'sam', displayName: 'SK', email: 'sam@example.com' })).fetchImpl)
  assert.equal(readSession()?.user.needsEmail, undefined)
  assert.equal(readSession()?.user.email, 'sam@example.com')
  assert.equal(writes, 1)

  // Nothing changed: no write, so a screen that refreshes when it opens can't loop.
  await refreshAccount(SERVER, fakeFetch(() => json(200, { userId: 'u1', username: 'sam', displayName: 'SK', email: 'sam@example.com' })).fetchImpl)
  assert.equal(writes, 1)

  // Asked for later, still a full account without one.
  await refreshAccount(SERVER, fakeFetch(() => json(200, { userId: 'u1', username: 'sam', displayName: 'SK', needsEmail: true })).fetchImpl)
  assert.equal(readSession()?.user.needsEmail, true)
  assert.equal(readSession()?.user.email, undefined)
  unsubscribe()
})

test('refreshAccount leaves the session alone when signed out, refused, offline or for another account', async () => {
  const { fetchImpl, calls } = fakeFetch(() => json(200, {}))
  await refreshAccount(SERVER, fetchImpl)
  assert.equal(calls.length, 0)

  writeSession(session({ needsEmail: true }))
  await refreshAccount(SERVER, fakeFetch(() => json(401, {})).fetchImpl)
  await refreshAccount(SERVER, failingFetch)
  await refreshAccount(SERVER, fakeFetch(() => json(200, { userId: 'someone-else', username: 'x', displayName: 'XX' })).fetchImpl)
  assert.equal(readSession()?.user.needsEmail, true)
})

test('checkPasswordResetLink gives the address for a live link, posts the token and uses no sign-in', async () => {
  writeSession(session())
  const { fetchImpl, calls } = fakeFetch(() => json(200, { email: 'sam@example.com' }))

  assert.deepEqual(await checkPasswordResetLink(SERVER, 'the-token', fetchImpl), { ok: true, email: 'sam@example.com' })
  assert.equal(calls[0].url, `${SERVER}/auth/password-reset/check`)
  assert.deepEqual(JSON.parse(String(calls[0].init.body)), { token: 'the-token' })
  assert.equal(header(calls[0], 'Authorization'), undefined)
})

test('checkPasswordResetLink tells a dead link from a server it could not reach', async () => {
  const expired = await checkPasswordResetLink(SERVER, 't', fakeFetch(() => json(410, { reason: 'link_expired' })).fetchImpl)
  assert.equal(expired.ok === false && expired.reason, 'expired')
  const offline = await checkPasswordResetLink(SERVER, 't', failingFetch)
  assert.equal(offline.ok === false && offline.reason, 'failed')
  const odd = await checkPasswordResetLink(SERVER, 't', fakeFetch(() => json(200, {})).fetchImpl)
  assert.equal(odd.ok === false && odd.reason, 'failed')
})
