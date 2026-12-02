import assert from 'node:assert/strict'
import { execFileSync, spawnSync } from 'node:child_process'
import { existsSync, mkdtempSync, readdirSync, readFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import { describe, it } from 'node:test'
import { fileURLToPath } from 'node:url'
import { runChangedFileRoute } from '../scripts/changed-file-route.mjs'
import {
  allGroupsRoute,
  groupsForPath,
  nativeGroups,
  routeNativeGroups,
  routeOutputKey,
} from '../scripts/native-group-routing.mjs'
import {
  entryWorkflowFile,
  readEntryWorkflow,
  readReusableWorkflow,
  reusableWorkflowFiles,
} from './native-workflows.mjs'
import { jobBlock } from './workflow-job-block.mjs'

const repositoryRoot = fileURLToPath(new URL('..', import.meta.url))
const router = join(repositoryRoot, 'scripts/native-group-routing.mjs')
const entry = readEntryWorkflow()

const none = Object.fromEntries(nativeGroups.map(group => [routeOutputKey(group), false]))
const only = (...groups) => ({
  ...none,
  ...Object.fromEntries(groups.map(group => [routeOutputKey(group), true])),
})
const route = (paths, eventName = 'pull_request') => routeNativeGroups(paths, eventName)

// The reusable workflow that owns each group.
const workflowForGroup = {
  'swift-ui': 'native-swift-ui.yml',
  'swift-periphery': 'native-swift-periphery.yml',
  android: 'native-android.yml',
  'apple-apps': 'native-apple-apps.yml',
  'dotnet-apps': 'native-dotnet-apps.yml',
}

describe('native group routing', () => {
  it('skips every group for an npm-only dependency bump', () => {
    assert.deepEqual(route(['package.json', 'pnpm-lock.yaml']), none)
  })

  it('skips every group for the changes of pull request 808', () => {
    // Files changed by vouchington-clients#808: local Linux setup, the portable .NET harness, Node
    // tests and docs. No group job runs any of them (the harness runs in dotnet-portable only).
    assert.deepEqual(
      route([
        'dev/linux-doctor',
        'dev/linux-native-images.sh',
        'dev/setup-linux',
        'docs/development/linux-agent-setup.md',
        'dotnet-clients/tooling/harness.sh',
        'tests/android-state-directory-times.test.mjs',
        'tests/dotnet-harness-host.test.mjs',
        'tests/linux-setup.test.mjs',
      ]),
      none,
    )
  })

  it('routes .NET sources to the .NET apps only', () => {
    assert.deepEqual(
      route(['dotnet-clients/src/Voucha.Client.Core/Chat/ChatConversationViewModel.cs']),
      only('dotnet-apps'),
    )
    assert.deepEqual(
      route(['dotnet-clients/tests/Voucha.Client.Core.Tests/A.cs']),
      only('dotnet-apps'),
    )
  })

  it('routes Swift packages to every Swift group and not the .NET apps', () => {
    const swift = ['swift-ui', 'swift-periphery', 'android', 'apple-apps']
    for (const path of [
      'swift-clients/core/Sources/VouchaCore/Thing.swift',
      'swift-clients/core/Tests/VouchaCoreTests/ThingTests.swift',
      'swift-clients/ui/Sources/VouchaFeatures/View.swift',
      'swift-clients/test-support/Package.swift',
      'swift-clients/tooling/generate.sh',
      'dev/lib/toolchain-range.sh',
    ])
      assert.deepEqual(route([path]), only(...swift), path)
  })

  it('routes the Android app files to Android only', () => {
    assert.deepEqual(
      route([
        'swift-clients/apps/android/Package.swift',
        'swift-clients/apps/android/Android/app/build.gradle.kts',
        'swift-clients/apps/android/Sources/VouchaAndroid/Skip/skip.yml',
        'swift-clients/apps/android/tooling/pre-push.sh',
      ]),
      only('android'),
    )
  })

  it('routes Apple app files to the Apple apps and the UI tests that read them', () => {
    // LocalLLMPlatformWiringTests reads each platform's project.yml, Info.plist, and InfoPlist.strings.
    for (const path of [
      'swift-clients/apps/iOS/project.yml',
      'swift-clients/apps/iOS/Resources/en.lproj/InfoPlist.strings',
    ])
      assert.deepEqual(route([path]), only('swift-ui', 'apple-apps'), path)
    assert.deepEqual(
      route(['swift-clients/apps/iOS/Sources/VouchaApp.swift']),
      only('swift-ui', 'apple-apps'),
    )
  })

  it('routes macOS and shared production app sources to Periphery', () => {
    for (const path of [
      'swift-clients/apps/macOS/Info.plist',
      'swift-clients/apps/macOS/Sources/VouchaApp.swift',
      'swift-clients/apps/shared-app/RootView.swift',
    ])
      assert.deepEqual(route([path]), only('swift-ui', 'swift-periphery', 'apple-apps'), path)
  })

  it('selects every group for a path no rule names', () => {
    for (const path of [
      'weird/new-file.txt',
      'swift-clients/apps/new-platform/App.swift',
      '.gitattributes',
    ])
      assert.deepEqual(route([path]), allGroupsRoute, path)
    assert.deepEqual(route(['package.json', 'weird/new-file.txt']), allGroupsRoute)
  })

  it('selects every group for CI definitions, the toolchain, the contract, and the router', () => {
    for (const path of [
      '.github/actions/x/action.yml',
      '.github/actions/prepare-native-contract/action.yml',
      '.github/workflows/native-contract-tests.yml',
      'contracts/vouchington.json',
      '.mise.toml',
      'global.json',
      '.nvmrc',
      'scripts/native-group-routing.mjs',
      'scripts/changed-file-route.mjs',
      'scripts/contracts-pull.mjs',
    ])
      assert.deepEqual(route([path]), allGroupsRoute, path)
  })

  it('selects a group for its own workflow and no other group', () => {
    for (const [group, file] of Object.entries(workflowForGroup)) {
      assert.deepEqual(route([`.github/workflows/${file}`]), only(group), file)
    }
  })

  it('does not select a group for documentation or other workflows', () => {
    assert.deepEqual(route(['README.md', 'swift-clients/ui/README.md', 'docs/a.png']), none)
    assert.deepEqual(route(['.github/workflows/validate.yml', '.github/dependabot.yml']), none)
  })

  it('unions the groups of every changed path', () => {
    assert.deepEqual(
      route(['dotnet-clients/src/Voucha.Client.App/A.cs', 'swift-clients/apps/android/A.swift']),
      only('dotnet-apps', 'android'),
    )
  })

  it('runs every group on a push to main and on an empty diff', () => {
    assert.deepEqual(route(['package.json'], 'push'), allGroupsRoute)
    assert.deepEqual(route([], 'pull_request'), allGroupsRoute)
    assert.deepEqual(route([], 'merge_group'), allGroupsRoute)
  })

  it('writes every group to GITHUB_OUTPUT, all true when the diff cannot be computed', () => {
    const output = join(mkdtempSync(join(tmpdir(), 'native-group-')), 'output')
    const previous = process.env.GITHUB_OUTPUT
    process.env.GITHUB_OUTPUT = output
    try {
      runChangedFileRoute({
        argv: ['node', 'script', 'a'.repeat(40), 'b'.repeat(40)],
        eventName: 'pull_request',
        repositoryRoot: mkdtempSync(join(tmpdir(), 'native-group-root-')),
        select: paths => routeNativeGroups(paths, 'pull_request'),
        logLabel: 'Native group changed-file route',
        fallback: { ...allGroupsRoute },
      })
    } finally {
      if (previous === undefined) delete process.env.GITHUB_OUTPUT
      else process.env.GITHUB_OUTPUT = previous
    }
    assert.equal(
      readFileSync(output, 'utf8'),
      nativeGroups.map(group => `${routeOutputKey(group)}=true\n`).join(''),
    )
  })

  it('runs every group when the route arguments are malformed', () => {
    const output = join(mkdtempSync(join(tmpdir(), 'native-group-')), 'output')
    const result = spawnSync(process.execPath, [router, 'main', 'HEAD'], {
      env: { ...process.env, GITHUB_OUTPUT: output },
      encoding: 'utf8',
    })
    assert.equal(result.status, 0)
    assert.equal(
      readFileSync(output, 'utf8'),
      nativeGroups.map(group => `${routeOutputKey(group)}=true\n`).join(''),
    )
  })
})

// Evidence checks: the rules must keep covering what the native jobs actually read.
describe('native group routing evidence', () => {
  const listFiles = directory =>
    readdirSync(join(repositoryRoot, directory), { recursive: true, withFileTypes: true })
      .filter(entryItem => entryItem.isFile())
      .map(entryItem => join(entryItem.parentPath, entryItem.name).slice(repositoryRoot.length))

  const nativeWorkflowFiles = readdirSync(join(repositoryRoot, '.github/workflows')).filter(name =>
    name.startsWith('native-'),
  )

  // `scripts/<name>` references in the native workflows and composite actions, plus the imports of
  // each (the closure a group job can reach).
  function reachableScripts() {
    const sources = [
      ...nativeWorkflowFiles.map(name => `.github/workflows/${name}`),
      ...listFiles('.github/actions'),
    ]
    const seen = new Set()
    const visit = path => {
      // The router names every script it classifies, so reading its text would reach them all.
      if (path === 'scripts/native-group-routing.mjs') return
      if (seen.has(path) || !existsSync(join(repositoryRoot, path))) return
      seen.add(path)
      const text = readFileSync(join(repositoryRoot, path), 'utf8')
      for (const match of text.matchAll(/(?:from\s+|import\()\s*'(\.[^']+)'/gu))
        visit(join(dirname(path), match[1]))
      for (const match of text.matchAll(/scripts\/[\w.-]+\.(?:mjs|py|sh)/gu)) visit(match[0])
    }
    for (const source of sources) {
      const text = readFileSync(join(repositoryRoot, source), 'utf8')
      for (const match of text.matchAll(/scripts\/[\w.-]+\.(?:mjs|py|sh)/gu)) visit(match[0])
    }
    return [...seen].filter(path => path.startsWith('scripts/'))
  }

  it('never skips every group for a script a native workflow or action reaches', () => {
    const reached = reachableScripts()
    assert.ok(reached.includes('scripts/contracts-pull.mjs'))
    assert.ok(reached.includes('scripts/swift-ui-test-artifact.py'))
    for (const path of reached) {
      assert.ok(
        groupsForPath(path).length > 0,
        `${path} is reached by a native job but routes nowhere`,
      )
    }
  })

  it('selects every group for the scripts prepare-native-contract runs in each group job', () => {
    const closure = new Set()
    const visit = path => {
      if (closure.has(path)) return
      closure.add(path)
      const text = readFileSync(join(repositoryRoot, path), 'utf8')
      for (const match of text.matchAll(/(?:from\s+|import\()\s*'(\.[^']+)'/gu))
        visit(join(dirname(path), match[1]))
    }
    visit('scripts/contract-artifact.mjs')
    visit('scripts/contracts-pull.mjs')
    for (const path of closure) assert.deepEqual(groupsForPath(path), nativeGroups, path)
  })

  it('routes each group workflow, and nothing else under native-*, to its own group', () => {
    assert.deepEqual(
      nativeWorkflowFiles.sort(),
      [entryWorkflowFile, ...reusableWorkflowFiles].sort(),
      'a new native workflow needs a routing rule',
    )
    for (const [group, file] of Object.entries(workflowForGroup)) {
      assert.deepEqual(groupsForPath(`.github/workflows/${file}`), [group])
    }
  })

  it('routes every path a group workflow hashes into its cache key to that group', () => {
    for (const [group, file] of Object.entries(workflowForGroup)) {
      const workflow = readReusableWorkflow(file)
      const hashed = [...workflow.matchAll(/hashFiles\(([^)]*)\)/gu)]
        .flatMap(match => [...match[1].matchAll(/'candidate-clients\/([^']+)'/gu)])
        .map(match => match[1])
      for (const pattern of hashed) {
        const path = pattern.replaceAll('**', 'x').replaceAll('*', 'x')
        assert.ok(groupsForPath(path).includes(group), `${file} hashes ${pattern}`)
      }
    }
  })

  it('routes the app sources the Swift UI source tests read to the Swift UI group', () => {
    const tests = listFiles('swift-clients/ui/Tests').filter(path => path.endsWith('.swift'))
    let read = 0
    for (const path of tests) {
      const text = readFileSync(join(repositoryRoot, path), 'utf8')
      for (const match of text.matchAll(/"(swift-clients\/(?:apps|core)\/[\w+./-]+\.swift)"/gu)) {
        read += 1
        assert.ok(groupsForPath(match[1]).includes('swift-ui'), `${path} reads ${match[1]}`)
      }
    }
    assert.ok(read > 0, 'the UI source tests read app files')
  })

  it('routes every .NET project file to the .NET apps', () => {
    for (const path of listFiles('dotnet-clients').filter(item =>
      /\.(cs|csproj|xaml)$/u.test(item),
    )) {
      assert.ok(groupsForPath(path).includes('dotnet-apps'), path)
    }
  })

  it('selects the .NET apps for the one Swift tooling file the MAUI build reads', () => {
    const targets = readFileSync(
      join(repositoryRoot, 'dotnet-clients/src/Voucha.Client.App/TurnstileSiteKey.targets'),
      'utf8',
    )
    assert.match(targets, /swift-clients\/tooling\/turnstile-test-site-keys\.txt/u)
    assert.ok(
      groupsForPath('swift-clients/tooling/turnstile-test-site-keys.txt').includes('dotnet-apps'),
    )
  })
})

describe('native group routing in the workflow', () => {
  const verify = jobBlock(entry, 'verify')

  it('exposes one verify output per group from the router step', () => {
    for (const group of nativeGroups) {
      assert.ok(
        verify.includes(
          `      ${routeOutputKey(group)}: \${{ steps.native-group-route.outputs.${routeOutputKey(group)} }}`,
        ),
        group,
      )
    }
  })

  it('routes from the verified candidate diff with the same inputs as the Windows routes', () => {
    const step = verify.slice(verify.indexOf('- name: Route native platform groups'))
    const body = step.split(/\n {6}- name:/u)[0]
    assert.ok(body.includes('id: native-group-route'))
    assert.ok(body.includes('working-directory: candidate-clients'))
    assert.ok(body.includes('BASE_SHA: ${{ steps.identity.outputs.base_sha }}'))
    assert.ok(body.includes('REVISION_SHA: ${{ steps.identity.outputs.revision_sha }}'))
    assert.ok(body.includes('EVENT_NAME: ${{ github.event_name }}'))
    assert.ok(body.includes('node scripts/native-group-routing.mjs "$BASE_SHA" "$REVISION_SHA"'))
  })

  it('gives every group caller an if on its own route output', () => {
    for (const group of nativeGroups) {
      const caller = jobBlock(entry, group)
      assert.match(caller, /^ {4}uses: \.\/\.github\/workflows\/native-[\w-]+\.yml$/mu, group)
      assert.ok(
        caller.includes(
          `    if: \${{ needs.verify.outputs.${routeOutputKey(group)} == 'true' }}\n`,
        ),
        group,
      )
      for (const other of nativeGroups.filter(item => item !== group)) {
        assert.ok(!caller.includes(routeOutputKey(other)), `${group} reads ${other}`)
      }
    }
  })

  it('runs Swift patch coverage only when the Swift UI group runs', () => {
    const coverage = jobBlock(entry, 'swift-patch-coverage')
    assert.ok(
      coverage.includes(
        "    if: ${{ github.event_name != 'push' && needs.verify.outputs.route-swift-ui == 'true' }}\n",
      ),
    )
    assert.match(coverage, /^ {4}needs: \[verify, test-swift-core, swift-ui\]$/mu)
  })

  describe('Tests gate', () => {
    const tests = jobBlock(entry, 'tests')
    const expression = entry
      .slice(entry.lastIndexOf('jq -e --arg docs'))
      .split("'\n")[1]
      .split("\n          '")[0]
    const needNames = [
      ...tests.match(/^ {4}needs:\n((?: {6}- [\w-]+\n)+)/mu)[1].matchAll(/- ([\w-]+)/gu),
    ].map(match => match[1])
    // The route output that may excuse a skipped need.
    const routeOf = { 'swift-patch-coverage': 'swift-ui' }
    const groupOf = need => routeOf[need] ?? (nativeGroups.includes(need) ? need : undefined)

    const accepts = (results, routes, docs = 'false') => {
      const input = JSON.stringify({
        ...Object.fromEntries(needNames.map(need => [need, { result: 'success' }])),
        verify: { result: 'success', outputs: routes },
        ...results,
      })
      try {
        execFileSync('jq', ['-e', '--arg', 'docs', docs, expression], {
          input,
          stdio: ['pipe', 'pipe', 'pipe'],
        })
        return true
      } catch (error) {
        assert.equal(error.status, 1)
        return false
      }
    }
    const routes = (...falseGroups) =>
      Object.fromEntries(
        nativeGroups.map(group => [routeOutputKey(group), String(!falseGroups.includes(group))]),
      )

    it('accepts every need succeeding', () => {
      assert.equal(accepts({}, routes()), true)
    })

    it('accepts a skipped caller only when its own route output is false', () => {
      for (const need of needNames.filter(groupOf)) {
        const group = groupOf(need)
        const skipped = { [need]: { result: 'skipped' } }
        assert.equal(accepts(skipped, routes(group)), true, `${need} skipped, route false`)
        assert.equal(accepts(skipped, routes()), false, `${need} skipped, route true`)
        assert.equal(accepts(skipped, {}), false, `${need} skipped, route missing`)
        assert.equal(accepts(skipped, undefined), false, `${need} skipped, no outputs`)
        assert.equal(
          accepts(skipped, { ...routes(), [routeOutputKey(group)]: 'False' }),
          false,
          `${need} skipped, route not exactly false`,
        )
        for (const other of nativeGroups.filter(item => item !== group)) {
          assert.equal(accepts(skipped, routes(other)), false, `${need} skipped, ${other} false`)
        }
        assert.equal(accepts({ [need]: { result: 'failure' } }, routes(group)), false, need)
        assert.equal(accepts({ [need]: { result: 'cancelled' } }, routes(group)), false, need)
      }
    })

    it('never excuses a skipped need that has no route', () => {
      for (const need of needNames.filter(item => !groupOf(item))) {
        assert.equal(
          accepts({ [need]: { result: 'skipped' } }, routes(...nativeGroups)),
          false,
          need,
        )
      }
    })

    it('keeps the docs-only branch', () => {
      const skipped = Object.fromEntries(
        needNames
          .filter(need => !['produce', 'verify'].includes(need))
          .map(need => [need, { result: 'skipped' }]),
      )
      assert.equal(accepts(skipped, routes(), 'true'), true)
      assert.equal(accepts(skipped, routes(), 'false'), false)
    })

    it('covers every caller job in the needs list', () => {
      for (const group of nativeGroups) assert.ok(needNames.includes(group), group)
      assert.ok(needNames.includes('swift-patch-coverage'))
    })
  })
})
