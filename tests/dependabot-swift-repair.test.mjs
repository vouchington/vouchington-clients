import assert from 'node:assert/strict'
import { mkdir, mkdtemp, readFile, rm, writeFile } from 'node:fs/promises'
import { execFileSync } from 'node:child_process'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { describe, it } from 'node:test'
import { fileURLToPath } from 'node:url'

import {
  parseRawGitDiff,
  parseSkipDependency,
  validateDependabotPullRequest,
  validateMaterializerSource,
  validatePublishedArtifactPaths,
  validatePublishedCommitPaths,
  validatePullRequestPaths,
  validateProvenance,
  validateSkipManifestDelta,
  validateSkipResolvedDelta,
  validateSwiftAndroidRepairProvenance,
  validateSwiftAndroidRepairPullRequest,
} from '../scripts/validate-dependabot-swift-repair.mjs'
import {
  createSwiftAndroidProvenance,
  hashSkipArchive,
  materializeSkipSdkSource,
  resolveSkipRelease,
} from '../scripts/repair-dependabot-swift-android.mjs'

const manifest = await readFile(
  new URL('../swift-clients/apps/android/Package.swift', import.meta.url),
  'utf8',
)
const resolved = JSON.parse(
  await readFile(
    new URL('../swift-clients/apps/android/Package.resolved', import.meta.url),
    'utf8',
  ),
)
const materializer = await readFile(
  new URL('../swift-clients/apps/android/tooling/materialize-skip-sdk.sh', import.meta.url),
  'utf8',
)
const sha = 'a'.repeat(40)
const trustedSkipVersion = parseSkipDependency(manifest).version

function nextPatchVersion(version) {
  const [major, minor, patch] = version.split('.').map(Number)
  return `${major}.${minor}.${patch + 1}`
}

const candidateSkipVersion = nextPatchVersion(trustedSkipVersion)

function candidateResolved(version = candidateSkipVersion) {
  const candidate = structuredClone(resolved)
  candidate.originHash = 'b'.repeat(64)
  const skip = candidate.pins.find(pin => pin.identity === 'skip')
  skip.state.version = version
  skip.state.revision = sha
  return candidate
}

describe('Swift Android Dependabot repair validation', () => {
  it('skips Android lock changes from a non-Android Swift update directory', async () => {
    const root = await mkdtemp(join(tmpdir(), 'swift-repair-classifier-'))
    try {
      const git = (...args) => execFileSync('git', args, { cwd: root, encoding: 'utf8' }).trim()
      git('init', '--quiet')
      await mkdir(join(root, 'swift-clients/apps/android'), { recursive: true })
      await writeFile(join(root, 'swift-clients/apps/android/Package.resolved'), 'trusted\n')
      git('add', '.')
      git('-c', 'user.name=Test', '-c', 'user.email=test@example.com', 'commit', '-m', 'base')
      const baseSha = git('rev-parse', 'HEAD')
      await writeFile(join(root, 'swift-clients/apps/android/Package.resolved'), 'updated\n')
      git('add', '.')
      git('-c', 'user.name=Test', '-c', 'user.email=test@example.com', 'commit', '-m', 'update')
      const headSha = git('rev-parse', 'HEAD')
      const outputPath = join(root, 'github-output')
      const classifier = new URL(
        '../scripts/classify-dependabot-swift-android-repair.mjs',
        import.meta.url,
      )

      execFileSync(process.execPath, [fileURLToPath(classifier), baseSha, headSha, outputPath], {
        cwd: root,
        env: {
          ...process.env,
          PACKAGE_ECOSYSTEM: 'swift',
          DIRECTORY: '/swift-clients/core',
          UPDATED_DEPENDENCIES_JSON: JSON.stringify([{ dependencyName: 'org.swift.swift-crypto' }]),
        },
      })

      assert.equal(await readFile(outputPath, 'utf8'), 'repair-kind=none\n')
    } finally {
      await rm(root, { recursive: true, force: true })
    }
  })

  it('classifies a Dependabot Skip bump for Android repair', async () => {
    const root = await mkdtemp(join(tmpdir(), 'swift-repair-classifier-'))
    try {
      const git = (...args) => execFileSync('git', args, { cwd: root, encoding: 'utf8' }).trim()
      const lock = 'swift-clients/apps/android/Package.resolved'
      git('init', '--quiet')
      await mkdir(join(root, 'swift-clients/apps/android'), { recursive: true })
      await writeFile(join(root, lock), 'trusted\n')
      git('add', '.')
      git('-c', 'user.name=Test', '-c', 'user.email=test@example.com', 'commit', '-m', 'base')
      const baseSha = git('rev-parse', 'HEAD')
      await writeFile(join(root, lock), 'updated\n')
      git('add', '.')
      git('-c', 'user.name=Test', '-c', 'user.email=test@example.com', 'commit', '-m', 'update')
      const headSha = git('rev-parse', 'HEAD')
      const repository = 'owner/name'
      const headRef = 'dependabot/swift/skip'
      const livePath = join(root, 'live.json')
      await writeFile(
        livePath,
        JSON.stringify({
          user: { login: 'dependabot[bot]' },
          state: 'open',
          draft: false,
          changed_files: 1,
          base: { ref: 'main', sha: baseSha, repo: { full_name: repository } },
          head: { ref: headRef, sha: headSha, repo: { full_name: repository } },
        }),
      )
      const diffPath = join(root, 'diff')
      await writeFile(diffPath, `:100644 100644 ${sha} ${'b'.repeat(40)} M\0${lock}\0`)
      const outputPath = join(root, 'github-output')
      const classifier = new URL(
        '../scripts/classify-dependabot-swift-android-repair.mjs',
        import.meta.url,
      )

      execFileSync(process.execPath, [fileURLToPath(classifier), baseSha, headSha, outputPath], {
        cwd: root,
        env: {
          ...process.env,
          PACKAGE_ECOSYSTEM: 'swift',
          DIRECTORY: '/swift-clients/apps/android',
          UPDATED_DEPENDENCIES_JSON: JSON.stringify([
            { dependencyName: 'github.com/skiptools/skip' },
          ]),
          LIVE_PR_PATH: livePath,
          EXACT_DIFF_PATH: diffPath,
          DEFAULT_BRANCH: 'main',
          GITHUB_REPOSITORY: repository,
          HEAD_REF: headRef,
        },
      })

      assert.equal(await readFile(outputPath, 'utf8'), 'repair-kind=swift-android\n')
    } finally {
      await rm(root, { recursive: true, force: true })
    }
  })

  it('parses NUL-delimited raw git records and rejects symlinks, additions, and renames', () => {
    const raw = `:100644 100644 ${sha} ${'b'.repeat(40)} M\0swift-clients/apps/android/Package.swift\0`
    assert.deepEqual(parseRawGitDiff(raw)[0].path, 'swift-clients/apps/android/Package.swift')
    assert.deepEqual(
      parseRawGitDiff(Buffer.from(raw))[0].path,
      'swift-clients/apps/android/Package.swift',
    )
    assert.deepEqual(
      parseRawGitDiff(
        `:100755 100755 ${sha} ${'b'.repeat(40)} M\0swift-clients/apps/android/tooling/materialize-skip-sdk.sh\0`,
      )[0].path,
      'swift-clients/apps/android/tooling/materialize-skip-sdk.sh',
    )
    assert.throws(() =>
      parseRawGitDiff(
        `:100644 100644 ${sha} ${'b'.repeat(40)} M\0swift-clients/apps/android/tooling/materialize-skip-sdk.sh\0`,
      ),
    )
    assert.throws(() => parseRawGitDiff(`:120000 100644 ${sha} ${'b'.repeat(40)} M\0x\0`))
    assert.throws(() => parseRawGitDiff(`:100644 100644 ${sha} ${'b'.repeat(40)} A\0x\0`))
    assert.throws(() => parseRawGitDiff(null))
  })

  it('accepts only the three established Dependabot path sets', () => {
    validatePullRequestPaths(['swift-clients/apps/android/Package.resolved'])
    validatePullRequestPaths([
      'swift-clients/apps/android/Package.swift',
      'swift-clients/apps/android/Package.resolved',
    ])
    validatePullRequestPaths([
      'swift-clients/apps/android/Package.swift',
      'swift-clients/apps/android/Package.resolved',
      'swift-clients/apps/android/tooling/materialize-skip-sdk.sh',
    ])
    assert.throws(() => validatePullRequestPaths(['swift-clients/apps/android/Package.swift']))
    assert.throws(() =>
      validatePublishedCommitPaths([
        'swift-clients/apps/android/tooling/materialize-skip-sdk.sh',
        'dependabot-swift-android-provenance.json',
      ]),
    )
    validatePublishedArtifactPaths([
      'swift-clients/apps/android/tooling/materialize-skip-sdk.sh',
      'dependabot-swift-android-provenance.json',
    ])
  })

  it('allows only complete version repairs or paired checksum changes', () => {
    const companions = [
      'swift-clients/apps/android/tooling/materialize-skip-host.sh',
      'tests/native-toolchain-pins.test.mjs',
      'swift-clients/apps/android/README.md',
    ]
    const paths = [...companions, 'swift-clients/apps/android/tooling/materialize-skip-sdk.sh']
    validatePublishedCommitPaths(paths)
    validatePublishedCommitPaths(companions)
    validatePublishedCommitPaths([paths[0], paths[3]])
    assert.throws(() => validatePublishedCommitPaths([paths[1], paths[3]]))
    assert.throws(() => validatePublishedCommitPaths([paths[3]]))
    assert.throws(() => validatePublishedCommitPaths(paths.slice(1)))
    assert.throws(() => validatePublishedCommitPaths([...paths, 'tests/extra.mjs']))
    assert.throws(() =>
      validatePullRequestPaths([...paths, 'swift-clients/apps/android/Package.resolved']),
    )
  })

  it('requires the manifest delta to contain exactly one Skip version replacement', () => {
    const candidate = manifest.replace(
      `exact: "${trustedSkipVersion}"`,
      `exact: "${candidateSkipVersion}"`,
    )
    assert.deepEqual(
      validateSkipManifestDelta(manifest, candidate).candidateVersion,
      candidateSkipVersion,
    )
    assert.throws(() => validateSkipManifestDelta(manifest, `${candidate}\n// injected`))
  })

  it('freezes non-Skip pins while permitting fully specified transitive additions', () => {
    const candidate = candidateResolved()
    assert.equal(
      validateSkipResolvedDelta(resolved, candidate, candidateSkipVersion).candidateRevision,
      sha,
    )
    const tampered = structuredClone(candidate)
    const unrelatedPin = tampered.pins.find(pin => pin.identity !== 'skip')
    assert.ok(unrelatedPin, 'fixture requires one non-Skip pin')
    unrelatedPin.state.revision = sha
    assert.throws(() =>
      validateSkipResolvedDelta(resolved, tampered, nextPatchVersion(candidateSkipVersion)),
    )
  })

  it('validates trusted Dependabot identity, repository, ref, and full SHAs', () => {
    const metadata = {
      run_id: 42,
      repository: { full_name: 'vouchington/vouchington-clients', default_branch: 'main' },
      pull_request: {
        number: 7,
        user: { login: 'dependabot[bot]' },
        base: { ref: 'main', sha: sha, repo: { full_name: 'vouchington/vouchington-clients' } },
        head: {
          ref: 'dependabot/swift/skip',
          sha: 'b'.repeat(40),
          repo: { full_name: 'vouchington/vouchington-clients' },
        },
      },
    }
    assert.equal(validateDependabotPullRequest(metadata).pullRequestNumber, 7)
    assert.throws(() =>
      validateDependabotPullRequest({
        ...metadata,
        pull_request: { ...metadata.pull_request, user: { login: 'evil' } },
      }),
    )
    const live = { ...metadata.pull_request, state: 'open', draft: false, changed_files: 1 }
    const raw = `:100644 100644 ${sha} ${'b'.repeat(40)} M\0swift-clients/apps/android/Package.resolved\0`
    validateSwiftAndroidRepairPullRequest(
      live,
      raw,
      'main',
      'vouchington/vouchington-clients',
      'dependabot/swift/skip',
      sha,
      'b'.repeat(40),
    )
    validateSwiftAndroidRepairPullRequest(
      live,
      Buffer.from(raw),
      'main',
      'vouchington/vouchington-clients',
      'dependabot/swift/skip',
      sha,
      'b'.repeat(40),
    )
    validateSwiftAndroidRepairPullRequest(
      { ...live, changed_files: 3 },
      `:100644 100644 ${sha} ${'b'.repeat(40)} M\0swift-clients/apps/android/Package.swift\0` +
        `:100644 100644 ${sha} ${'b'.repeat(40)} M\0swift-clients/apps/android/Package.resolved\0` +
        `:100755 100755 ${sha} ${'b'.repeat(40)} M\0swift-clients/apps/android/tooling/materialize-skip-sdk.sh\0`,
      'main',
      'vouchington/vouchington-clients',
      'dependabot/swift/skip',
      sha,
      'b'.repeat(40),
    )
    assert.throws(() =>
      validateSwiftAndroidRepairPullRequest(
        { ...live, head: { ...live.head, sha: 'c'.repeat(40) } },
        raw,
        'main',
        'vouchington/vouchington-clients',
        'dependabot/swift/skip',
        sha,
        'b'.repeat(40),
      ),
    )
  })

  it('materializes only the version and checksum fields and hashes the downloaded bytes', async () => {
    const source = materializeSkipSdkSource(materializer, candidateSkipVersion, 'c'.repeat(64))
    assert.equal(validateMaterializerSource(source).version, candidateSkipVersion)
    assert.match(source, /SKIP_MACOS_ZIP_SHA256="c{64}"/u)
    const archive = await hashSkipArchive({
      archiveUrl: 'unused',
      archiveBytes: new TextEncoder().encode('archive'),
    })
    assert.equal(archive.archiveSha256.length, 64)
  })

  it('reads upstream checksum metadata from the exact resolved revision', async () => {
    const revision = 'b'.repeat(40)
    const checksum = 'c'.repeat(64)
    const upstream = `package.targets += [.binaryTarget(\n  name: "skip",\n  url: "https://github.com/skiptools/skip/releases/download/1.9.8/skip-macos.zip",\n  checksum: "${checksum}"\n)]`
    let requested
    const result = await resolveSkipRelease({
      version: '1.9.8',
      revision,
      fetchImpl: async url => {
        requested = url
        return { ok: true, text: async () => upstream }
      },
    })
    assert.equal(
      requested,
      `https://raw.githubusercontent.com/skiptools/skip/${revision}/Package.swift`,
    )
    assert.equal(result.checksum, checksum)
  })

  function releaseFixture() {
    return createSwiftAndroidProvenance({
      repository: 'vouchington/vouchington-clients',
      pullRequestNumber: 7,
      runId: 42,
      baseSha: sha,
      headSha: 'b'.repeat(40),
      skipVersion: candidateSkipVersion,
      skipRevision: sha,
      archiveUrl: `https://github.com/skiptools/skip/releases/download/${candidateSkipVersion}/skip-macos.zip`,
      archiveSha256: 'c'.repeat(64),
      archiveChecksum: 'c'.repeat(64),
      manifestSha256: 'd'.repeat(64),
      resolvedSha256: 'e'.repeat(64),
      materializerSha256: 'f'.repeat(64),
    })
  }

  it('stages matching host, test and README pins from the verified SDK in a private index', async t => {
    const root = await mkdtemp(join(tmpdir(), 'skip-pins-'))
    t.after(() => rm(root, { recursive: true, force: true }))
    const options = {
      cwd: root,
      encoding: 'utf8',
      env: { ...process.env, GIT_INDEX_FILE: join(root, 'index') },
    }
    const git = (args, input) => execFileSync('git', args, { ...options, input })
    git(['init', '--quiet'])
    const host = 'swift-clients/apps/android/tooling/materialize-skip-host.sh'
    const test = 'tests/native-toolchain-pins.test.mjs'
    const readme = 'swift-clients/apps/android/README.md'
    const sdk = 'swift-clients/apps/android/tooling/materialize-skip-sdk.sh'
    const stage = (path, source) => {
      const blob = git(['hash-object', '-w', '--stdin'], source).trim()
      git([
        'update-index',
        '--add',
        '--cacheinfo',
        `${path === sdk ? '100755' : '100644'},${blob},${path}`,
      ])
    }
    for (const path of [host, test, readme])
      stage(path, await readFile(new URL(`../${path}`, import.meta.url)))
    const provenance = releaseFixture()
    await writeFile(join(root, 'release.json'), JSON.stringify(provenance))
    const run = () =>
      execFileSync(
        process.execPath,
        [fileURLToPath(new URL('../scripts/stage-skip-pins.mjs', import.meta.url)), 'release.json'],
        { ...options, stdio: 'pipe' },
      )
    stage(sdk, materializeSkipSdkSource(materializer, candidateSkipVersion, 'd'.repeat(64)))
    assert.throws(run, /SDK pins must match/)
    stage(
      sdk,
      materializeSkipSdkSource(materializer, candidateSkipVersion, provenance.archiveChecksum),
    )
    run()
    const staged = path => git(['cat-file', 'blob', `:${path}`])
    assert.deepEqual(
      validateMaterializerSource(staged(host)),
      validateMaterializerSource(staged(sdk)),
    )
    assert.ok(staged(readme).includes(`Skip Fuse ${candidateSkipVersion} `))
    assert.ok(staged(test).includes(`assert.equal(manifestVersion, '${candidateSkipVersion}')`))
    assert.ok(
      staged(test).includes(`/SKIP_VERSION="${candidateSkipVersion.replaceAll('.', '\\.')}"/u`),
    )

    const tree = git(['write-tree']).trim()
    const checksum = 'e'.repeat(64)
    await writeFile(
      join(root, 'release.json'),
      JSON.stringify({
        ...provenance,
        archiveChecksum: checksum,
        archiveSha256: checksum,
      }),
    )
    stage(sdk, materializeSkipSdkSource(materializer, candidateSkipVersion, checksum))
    run()
    const changed = git(['diff', '--cached', '--name-only', '-z', tree])
    assert.deepEqual(validatePublishedCommitPaths(changed), [host, sdk])
    assert.equal(validateMaterializerSource(staged(host)).checksum, checksum)
  })

  it('emits provenance with immutable context and source hashes', () => {
    const provenance = releaseFixture()
    assert.equal(provenance.mode, 'swift-android')
    assert.equal(provenance.version, 1)
    assert.equal(provenance.pullRequest, 7)
    assert.equal(provenance.workflowRun, 42)
    validateSwiftAndroidRepairProvenance(
      provenance,
      'vouchington/vouchington-clients',
      '7',
      '42',
      sha,
      'b'.repeat(40),
    )
    assert.throws(() =>
      validateSwiftAndroidRepairProvenance(
        provenance,
        'vouchington/vouchington-clients',
        '7',
        '43',
        sha,
        'b'.repeat(40),
      ),
    )
    assert.throws(() => validateProvenance({ ...provenance, unexpected: true }))
  })
})
