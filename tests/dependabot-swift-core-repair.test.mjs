import assert from 'node:assert/strict'
import { execFileSync, spawnSync } from 'node:child_process'
import {
  chmodSync,
  copyFileSync,
  mkdirSync,
  mkdtempSync,
  readFileSync,
  rmSync,
  writeFileSync,
} from 'node:fs'
import { tmpdir } from 'node:os'
import { delimiter, dirname, join } from 'node:path'
import { describe, it } from 'node:test'
import { fileURLToPath } from 'node:url'

const fixture = name => new URL(`./fixtures/swift-core-repair/${name}`, import.meta.url)
const script = name => fileURLToPath(new URL(`../scripts/${name}`, import.meta.url))

const CORE = 'swift-clients/core/Package.resolved'
const UI = 'swift-clients/ui/Package.resolved'
const ANDROID = 'swift-clients/apps/android/Package.resolved'
const INVENTORY = 'docs/development/apple-privacy-inventory-details.md'
const FILES = {
  [CORE]: 'core.Package.resolved',
  [UI]: 'ui.Package.resolved',
  [ANDROID]: 'android.Package.resolved',
  [INVENTORY]: 'inventory.md',
}
const BRANCH = 'dependabot/swift/swift-clients/core/swift-crypto'
const REPOSITORY = 'test/native'
const OLD = 'c'.repeat(40)
const NEW = 'e'.repeat(40)
const VERSION = '10.100.0'
const TAG = `apple/swift-crypto@${VERSION}`
const manifest = {
  path: 'Sources/Crypto/PrivacyInfo.xcprivacy',
  mode: '100644',
  sha: '1'.repeat(40),
}

const bumpCrypto = source => source.replace(OLD, NEW).replace('"5.3.0"', `"${VERSION}"`)

// A base commit, then the Dependabot head that `edit` produces from the core lock.
function repository(t, edit = bumpCrypto) {
  const root = mkdtempSync(join(tmpdir(), 'swift-core-repair-'))
  t.after(() => rmSync(root, { recursive: true, force: true }))
  const bin = join(root, '.fake/bin')
  mkdirSync(bin, { recursive: true })
  copyFileSync(fixture('gh'), join(bin, 'gh'))
  chmodSync(join(bin, 'gh'), 0o755)
  const state = {
    requests: join(root, '.fake/requests'),
    signed: true,
    tags: { [TAG]: NEW },
    trees: {
      [OLD]: { truncated: false, tree: [manifest] },
      [NEW]: { truncated: false, tree: [manifest] },
    },
  }
  const env = {
    ...process.env,
    PATH: `${bin}${delimiter}${process.env.PATH}`,
    FAKE_GH_STATE: join(root, '.fake/state.json'),
    GIT_INDEX_FILE: join(root, '.fake/repair.index'),
    GIT_AUTHOR_NAME: 'Test',
    GIT_AUTHOR_EMAIL: 'test@example.com',
    GIT_COMMITTER_NAME: 'Test',
    GIT_COMMITTER_EMAIL: 'test@example.com',
  }
  // Fixture commits use the repository's own index, not the private repair index.
  const plain = { ...env }
  delete plain.GIT_INDEX_FILE
  const git = (...args) =>
    execFileSync('git', args, { cwd: root, env: plain, encoding: 'utf8' }).trim()
  const write = (path, source) => {
    mkdirSync(dirname(join(root, path)), { recursive: true })
    writeFileSync(join(root, path), source)
  }
  const commit = message => {
    git('add', ...Object.keys(FILES))
    git('commit', '--quiet', '-m', message)
    return git('rev-parse', 'HEAD')
  }
  git('init', '--quiet')
  for (const [path, name] of Object.entries(FILES)) write(path, readFileSync(fixture(name)))
  const base = commit('base')
  git('switch', '--quiet', '-c', BRANCH)
  write(CORE, edit(readFileSync(join(root, CORE), 'utf8')))
  const head = commit('bump')

  const node = (name, args) => {
    writeFileSync(env.FAKE_GH_STATE, JSON.stringify(state))
    return spawnSync(process.execPath, [script(name), ...args], {
      cwd: root,
      env,
      encoding: 'utf8',
    })
  }
  const indexed = (...args) =>
    execFileSync('git', args, { cwd: root, env, encoding: 'utf8' }).trim()
  const stage = from => {
    indexed('read-tree', from)
    return node('repair-dependabot-swift-core.mjs', [base, from])
  }
  const publish = (expectedHead, tree = indexed('write-tree'), kind = 'swift-core') =>
    node('dependabot-repair-signed-commit.mjs', [kind, expectedHead, tree, REPOSITORY, BRANCH])
  const requests = () => readFileSync(state.requests, 'utf8')
  return { root, state, base, head, git, write, indexed, stage, publish, requests }
}

const pins = source =>
  Object.fromEntries(JSON.parse(source).pins.map(pin => [pin.identity, pin.state]))

describe('Dependabot .NET signed repair', () => {
  it('publishes only lock changes and refuses a stale head', t => {
    const repo = repository(t)
    const lock = 'dotnet-clients/src/Voucha.Client.Core/packages.lock.json'
    repo.write(lock, 'original')
    repo.git('add', lock)
    repo.git('commit', '-m', 'include lock')
    const head = repo.git('rev-parse', 'HEAD')
    repo.indexed('read-tree', head)
    repo.write(lock, 'repaired')
    repo.indexed('add', lock)
    const tree = repo.indexed('write-tree')
    const result = repo.publish(head, tree, 'dotnet-locks')
    assert.equal(result.status, 0, result.stderr)
    assert.equal(repo.git('show', `HEAD:${lock}`), 'repaired')
    const input = JSON.parse(repo.requests()).variables.input
    assert.equal(input.expectedHeadOid, head)
    assert.equal(input.message.body, '[dependabot skip]')
    const stale = repo.publish(head, tree, 'dotnet-locks')
    assert.notEqual(stale.status, 0)
    assert.match(stale.stderr, /Expected branch to point/u)
    assert.equal(repo.git('rev-parse', 'HEAD'), result.stdout.trim())
  })

  it('rejects Swift pins before sending a .NET mutation', t => {
    const repo = repository(t)
    const result = repo.publish(repo.base, repo.git('rev-parse', 'HEAD^{tree}'), 'dotnet-locks')
    assert.notEqual(result.status, 0)
    assert.match(result.stderr, /only the twelve/u)
    assert.throws(repo.requests, { code: 'ENOENT' })
  })
})

describe('Dependabot Swift core repair', () => {
  it('publishes the core pins to both downstream locks and the inventory as one commit', t => {
    const repo = repository(t)
    const staged = repo.stage(repo.head)
    assert.equal(staged.status, 0, staged.stderr)
    const published = repo.publish(repo.head)
    assert.equal(published.status, 0, published.stderr)

    const repaired = published.stdout.trim()
    assert.equal(repo.git('rev-parse', BRANCH), repaired)
    const read = path => repo.git('show', `${repaired}:${path}`)
    const bumped = { revision: NEW, version: VERSION }
    for (const path of [UI, ANDROID]) {
      const before = pins(repo.git('show', `${repo.head}:${path}`))
      assert.deepEqual(pins(read(path)), { ...before, 'swift-crypto': bumped })
    }
    assert.equal(JSON.parse(read(ANDROID)).originHash, 'origin')

    const inventory = read(INVENTORY)
    assert.match(
      inventory,
      new RegExp(`\\| swift-crypto +\\| ${VERSION.replaceAll('.', '\\.')} / \`${NEW}\` +\\|`, 'u'),
    )
    assert.ok(inventory.includes(`https://github.com/apple/swift-crypto/blob/${NEW}/Sources/`))
    assert.ok(!inventory.includes(OLD))
    const widths = inventory.split('\n').flatMap(line => (line[0] === '|' ? [line.length] : []))
    assert.equal(new Set(widths).size, 1, 'the table stays aligned')

    const { input } = JSON.parse(repo.requests()).variables
    assert.equal(input.expectedHeadOid, repo.head)
    assert.equal(input.message.body, '[dependabot skip]')
    assert.deepEqual(
      input.fileChanges.additions.map(addition => addition.path),
      [INVENTORY, ANDROID, UI],
    )
  })

  it('has nothing left to publish for an already repaired head', t => {
    const repo = repository(t)
    repo.stage(repo.head)
    const repaired = repo.publish(repo.head).stdout.trim()
    const again = repo.stage(repaired)
    assert.equal(again.status, 0, again.stderr)
    assert.equal(repo.indexed('write-tree'), repo.git('rev-parse', `${repaired}^{tree}`))
  })

  it('is refused when the branch head has moved', t => {
    const repo = repository(t)
    repo.stage(repo.head)
    const tree = repo.indexed('write-tree')
    assert.equal(repo.publish(repo.head, tree).status, 0)
    const moved = repo.git('rev-parse', BRANCH)

    const duplicate = repo.publish(repo.head, tree)
    assert.equal(duplicate.status, 1)
    assert.match(duplicate.stderr, /Expected branch to point to/u)
    assert.equal(repo.git('rev-parse', BRANCH), moved)
  })

  for (const [label, edit, arrange, message] of [
    [
      'adds a package identity',
      source => source.replace('"identity" : "swift-asn1"', '"identity" : "swift-new"'),
      () => {},
      /adds or removes a package identity/u,
    ],
    [
      'moves a package to another location',
      source => bumpCrypto(source).replace('apple/swift-crypto', 'fork/swift-crypto'),
      () => {},
      /moves swift-crypto/u,
    ],
    [
      'pins a revision other than the version tag',
      bumpCrypto,
      state => (state.tags[TAG] = 'f'.repeat(40)),
      /does not resolve to the pinned revision/u,
    ],
    [
      'changes an upstream privacy manifest',
      bumpCrypto,
      state => (state.trees[NEW].tree = [{ ...manifest, sha: '2'.repeat(40) }]),
      /changes its PrivacyInfo\.xcprivacy/u,
    ],
    [
      'returns a truncated upstream listing',
      bumpCrypto,
      state => (state.trees[NEW].truncated = true),
      /file listing is incomplete/u,
    ],
  ]) {
    it(`leaves a bump that ${label} to a person`, t => {
      const repo = repository(t, edit)
      arrange(repo.state)
      const staged = repo.stage(repo.head)
      assert.equal(staged.status, 1)
      assert.match(staged.stderr, message)
      assert.equal(repo.indexed('write-tree'), repo.git('rev-parse', `${repo.head}^{tree}`))
    })
  }

  it('refuses a tree that changes a file outside the repair outputs', t => {
    const repo = repository(t)
    repo.indexed('read-tree', repo.head)
    repo.write(CORE, 'changed\n')
    repo.indexed('add', CORE)
    const published = repo.publish(repo.head)
    assert.equal(published.status, 1)
    assert.match(published.stderr, /unexpected Swift core repair paths/u)
    assert.equal(repo.git('rev-parse', BRANCH), repo.head)
  })

  for (const [label, arrange, message] of [
    ['unsigned', state => (state.signed = false), /did not verify the signature/u],
    [
      'different from the validated tree',
      state => (state.publishedTree = '3'.repeat(40)),
      /does not hold the validated tree/u,
    ],
  ]) {
    it(`fails when the published commit is ${label}`, t => {
      const repo = repository(t)
      arrange(repo.state)
      repo.stage(repo.head)
      const published = repo.publish(repo.head)
      assert.equal(published.status, 1)
      assert.match(published.stderr, message)
    })
  }

  for (const [label, extra, status, output] of [
    ['a core lock bump', [], 0, 'repair-kind=swift-core\n'],
    ['a core bump that also changes another file', [UI], 1, ''],
  ]) {
    it(`classifies ${label}`, t => {
      const repo = repository(t)
      for (const path of extra) repo.write(path, 'changed\n')
      if (extra.length > 0) repo.git('commit', '--quiet', '-am', 'extra')
      const head = repo.git('rev-parse', 'HEAD')
      const changed = 1 + extra.length
      const live = join(repo.root, '.fake/live.json')
      writeFileSync(
        live,
        JSON.stringify({
          user: { login: 'dependabot[bot]' },
          state: 'open',
          draft: false,
          changed_files: changed,
          base: { ref: 'main', sha: repo.base, repo: { full_name: REPOSITORY } },
          head: { ref: BRANCH, sha: head, repo: { full_name: REPOSITORY } },
        }),
      )
      const diff = join(repo.root, '.fake/diff')
      writeFileSync(diff, `${repo.git('diff', '--raw', '--full-index', '-z', repo.base, head)}`)
      const outputPath = join(repo.root, '.fake/output')
      writeFileSync(outputPath, '')
      const result = spawnSync(
        process.execPath,
        [script('classify-dependabot-swift-android-repair.mjs'), repo.base, head, outputPath],
        {
          cwd: repo.root,
          encoding: 'utf8',
          env: {
            ...process.env,
            PACKAGE_ECOSYSTEM: 'swift',
            DIRECTORY: '/swift-clients/core',
            UPDATED_DEPENDENCIES_JSON: '[]',
            LIVE_PR_PATH: live,
            EXACT_DIFF_PATH: diff,
            DEFAULT_BRANCH: 'main',
            GITHUB_REPOSITORY: REPOSITORY,
            HEAD_REF: BRANCH,
          },
        },
      )
      assert.equal(result.status, status, result.stderr)
      assert.equal(readFileSync(outputPath, 'utf8'), output)
    })
  }
})
