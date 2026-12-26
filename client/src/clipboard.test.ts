import assert from 'node:assert/strict'
import test from 'node:test'
import { copyText } from './clipboard.ts'

test('copyText uses the clipboard when it has one', async () => {
  const written: string[] = []
  const clipboard = { writeText: async (text: string) => { written.push(text) } }
  let fallbackUsed = false

  assert.equal(await copyText('s3cret-pass', clipboard, () => { fallbackUsed = true; return true }), true)
  assert.deepEqual(written, ['s3cret-pass'])
  assert.equal(fallbackUsed, false)
})

test('copyText falls back when the clipboard refuses, or there is none', async () => {
  const refusing = { writeText: async () => { throw new Error('not allowed') } }
  assert.equal(await copyText('abc', refusing, () => true), true)
  assert.equal(await copyText('abc', undefined, () => true), true)
})

test('copyText says false, and never throws, when nothing works', async () => {
  const refusing = { writeText: async () => { throw new Error('not allowed') } }
  assert.equal(await copyText('abc', refusing, () => false), false)
  assert.equal(await copyText('abc', undefined, () => { throw new Error('no document') }), false)
})
