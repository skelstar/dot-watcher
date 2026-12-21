import assert from 'node:assert/strict'
import test from 'node:test'
import { currentPagePath, isEmailAddress, passwordProblem, safeReturnPath } from './accountRules.ts'
import { EMAIL_PROMPT_INTERVAL_MS, markAsked, readLastAsked, shouldAskForEmail } from './emailPrompt.ts'

test('passwordProblem says what is missing, in order', () => {
  assert.equal(passwordProblem('', ''), 'Use 8 or more characters')
  assert.equal(passwordProblem('short', 'short'), 'Use 8 or more characters')
  assert.equal(passwordProblem('long-enough', ''), "The two passwords don't match")
  assert.equal(passwordProblem('long-enough', 'long-enough-not'), "The two passwords don't match")
  assert.equal(passwordProblem('long-enough', 'long-enough'), null)
})

test('isEmailAddress takes ordinary addresses and trims', () => {
  assert.equal(isEmailAddress(' sam@example.com '), true)
  assert.equal(isEmailAddress('sam'), false)
  assert.equal(isEmailAddress('sam@example'), false)
  assert.equal(isEmailAddress('sam @example.com'), false)
})

test('safeReturnPath keeps only pages on this site', () => {
  assert.equal(safeReturnPath('/code/ABC123'), '/code/ABC123')
  assert.equal(safeReturnPath('/group/replay/ABC?x=1'), '/group/replay/ABC?x=1')
  assert.equal(safeReturnPath('/'), '/')
  for (const bad of [null, undefined, '', 'code/ABC', 'https://evil.example', '//evil.example', '/\\evil.example', 'javascript:alert(1)', '/a b', '/a\nb']) {
    assert.equal(safeReturnPath(bad), '/', String(bad))
  }
})

test('currentPagePath is the page they are on, but never the account link pages', () => {
  assert.equal(currentPagePath({ pathname: '/code/ABC123', search: '' }), '/code/ABC123')
  assert.equal(currentPagePath({ pathname: '/group/replay/ABC', search: '?t=1' }), '/group/replay/ABC?t=1')
  assert.equal(currentPagePath({ pathname: '/', search: '' }), '/')
  assert.equal(currentPagePath({ pathname: '/reset-password', search: '' }), null)
  assert.equal(currentPagePath({ pathname: '/confirm-email', search: '' }), null)
})

const user = { userId: 'u1', username: 'sam', displayName: 'SK' }

test('shouldAskForEmail asks only a full account that needs one, at most once a day', () => {
  const now = 1_800_000_000_000
  assert.equal(shouldAskForEmail({ ...user }, null, now), false)
  assert.equal(shouldAskForEmail({ ...user, needsEmail: false }, null, now), false)
  assert.equal(shouldAskForEmail({ ...user, needsEmail: true }, null, now), true)
  assert.equal(shouldAskForEmail({ ...user, needsEmail: true }, now - 60_000, now), false)
  assert.equal(shouldAskForEmail({ ...user, needsEmail: true }, now - EMAIL_PROMPT_INTERVAL_MS + 1, now), false)
  assert.equal(shouldAskForEmail({ ...user, needsEmail: true }, now - EMAIL_PROMPT_INTERVAL_MS, now), true)
})

test('markAsked and readLastAsked round-trip, and a bad value reads as never asked', () => {
  const data = new Map<string, string>()
  const store = {
    getItem: (key: string) => data.get(key) ?? null,
    setItem: (key: string, value: string) => { data.set(key, value) },
    removeItem: (key: string) => { data.delete(key) },
  }
  assert.equal(readLastAsked(store), null)
  markAsked(123456, store)
  assert.equal(readLastAsked(store), 123456)
  data.set('dotwatcher-email-prompt-at', 'garbage')
  assert.equal(readLastAsked(store), null)
  assert.equal(readLastAsked(null), null)
})
