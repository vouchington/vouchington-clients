import { execFileSync } from 'node:child_process'
import { readFile } from 'node:fs/promises'
import { materializeSkipSdkSource } from './repair-dependabot-swift-android.mjs'
import {
  assertion,
  SKIP_HOST_PATH,
  SKIP_README_PATH,
  SKIP_TEST_PATH,
  SWIFT_ANDROID_MATERIALIZER_PATH,
} from './swift-repair-common.mjs'
import {
  validateMaterializerSource,
  validateProvenance,
} from './validate-dependabot-swift-repair.mjs'

function git(args, input) {
  return execFileSync('git', args, { encoding: 'utf8', input })
}

function replacePin(source, before, after) {
  assertion(source.split(before).length === 2, `expected exactly one Skip pin: ${before}`)
  return source.replace(before, after)
}

function stage(path, transform) {
  assertion(
    git(['ls-files', '--stage', '--', path]).startsWith('100644 '),
    `invalid mode for ${path}`,
  )
  const source = git(['cat-file', 'blob', `:${path}`])
  const blob = git(['hash-object', '-w', '--stdin'], transform(source)).trim()
  git(['update-index', '--cacheinfo', `100644,${blob},${path}`])
}

assertion(process.env.GIT_INDEX_FILE, 'repair requires a private index')
const provenance = validateProvenance(JSON.parse(await readFile(process.argv[2], 'utf8')))
const sdk = git(['cat-file', 'blob', `:${SWIFT_ANDROID_MATERIALIZER_PATH}`])
const { version, checksum } = validateMaterializerSource(sdk)
assertion(
  version === provenance.skipVersion && checksum === provenance.archiveChecksum,
  'SDK pins must match the verified Skip release',
)
const previous = validateMaterializerSource(git(['cat-file', 'blob', `:${SKIP_HOST_PATH}`])).version
stage(SKIP_HOST_PATH, source => materializeSkipSdkSource(source, version, checksum))
stage(SKIP_README_PATH, source =>
  replacePin(source, `Skip Fuse ${previous} `, `Skip Fuse ${version} `),
)
stage(SKIP_TEST_PATH, source => {
  const updated = replacePin(
    source,
    `assert.equal(manifestVersion, '${previous}')`,
    `assert.equal(manifestVersion, '${version}')`,
  )
  const pattern = pin => `/SKIP_VERSION="${pin.replaceAll('.', '\\.')}"/u`
  return replacePin(updated, pattern(previous), pattern(version))
})
