import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import { jobBlock as readJobBlock } from './workflow-job-block.mjs'

const jobBlock = (workflow, job) => readJobBlock(workflow, job, `missing workflow job ${job}`)

test('unsigned macOS archive stays arm64 and keeps the packaging checks', () => {
  const workflow = readFileSync(
    new URL('../.github/workflows/release-macos-unsigned.yml', import.meta.url),
    'utf8',
  )
  const job = jobBlock(workflow, 'archive-and-assemble')
  const archive = job.slice(
    job.indexOf('- name: Archive without signing'),
    job.indexOf('- name: Export unsigned Copy App'),
  )
  const exported = job.slice(
    job.indexOf('- name: Export unsigned Copy App'),
    job.indexOf('- name: Assemble and verify unsigned DMG'),
  )
  const image = job.slice(job.indexOf('- name: Assemble and verify unsigned DMG'))

  assert.match(job, /^    timeout-minutes: 30$/mu)
  assert.match(archive, /timeout-minutes: 24/u)
  assert.match(exported, /timeout-minutes: 3/u)
  assert.match(image, /timeout-minutes: 3/u)
  assert.match(archive, /-destination 'generic\/platform=macOS'/u)
  assert.match(archive, /archive ARCHS=arm64 EXCLUDED_ARCHS=x86_64 /u)
  assert.match(archive, /CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO CODE_SIGN_IDENTITY=""/u)
  assert.match(archive, /lipo -archs "\$app\/Contents\/MacOS\/Vouchington"\)" = arm64/u)
  assert.match(exported, /UnsignedExportOptions\.plist/u)
  assert.match(
    exported,
    /CFBundleIdentifier' "\$app\/Contents\/Info\.plist"\)" = ai\.voucha\.macos/u,
  )
  assert.match(exported, /lipo -archs "\$app\/Contents\/MacOS\/Vouchington"\)" = arm64/u)
  assert.match(exported, /Signature=adhoc/u)
  assert.match(exported, /TeamIdentifier=not set/u)
  assert.match(exported, /code object is not signed at all/u)
  assert.match(archive, /Products\/Applications\/Vouchington\.app"/u)
  assert.match(exported, /unsigned-export\/Vouchington\.app"/u)
  assert.match(
    image,
    /hdiutil create .* -srcfolder "\$RUNNER_TEMP\/unsigned-export\/Vouchington\.app"/u,
  )
  assert.match(image, /Vouchington\.app\.dSYM\/Contents\/Resources\/DWARF\/Vouchington"/u)
  assert.match(image, /hdiutil verify/u)
  assert.match(image, /shasum -a 256/u)
  assert.match(job, /retention-days: 7/u)
})

test('pull requests trigger the archive only for packaging inputs', () => {
  const workflow = readFileSync(
    new URL('../.github/workflows/release-macos-unsigned.yml', import.meta.url),
    'utf8',
  )
  const paths = workflow
    .slice(workflow.indexOf('    paths:'), workflow.indexOf('  workflow_dispatch:'))
    .split('\n')
    .filter(line => line.startsWith('      - '))
    .map(line => line.slice(8))

  assert.ok(paths.includes('swift-clients/apps/macOS/project.yml'))
  assert.ok(paths.includes('swift-clients/apps/macOS/UnsignedExportOptions.plist'))
  assert.ok(paths.includes('.github/workflows/release-macos-unsigned.yml'))
  for (const broad of [
    'swift-clients/apps/macOS/**',
    'swift-clients/apps/shared-app/**',
    'swift-clients/core/**',
    'swift-clients/ui/**',
  ]) {
    assert.equal(paths.includes(broad), false, `${broad} would run the DMG job on source edits`)
  }
  assert.doesNotMatch(workflow, /^ {2}merge_group:/mu)
})
