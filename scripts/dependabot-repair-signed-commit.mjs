// Publishes a repair tree as one commit through createCommitOnBranch, so GitHub signs it.
// The commit is authored by the owner of GH_TOKEN; the API accepts no other author.
import { execFileSync } from 'node:child_process'
import { resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import {
  assertion,
  parseRawGitDiff,
  SHA1,
  validateCorePublishedPaths,
  validatePublishedCommitPaths,
} from './swift-repair-common.mjs'

import { validateDotnetRepairPublishedPaths } from './validate-dependabot-dotnet-repair-provenance.mjs'

const REPAIR_KINDS = Object.freeze({
  'dotnet-locks': {
    headline: 'chore(deps): regenerate all .NET locks',
    validatePaths: validateDotnetRepairPublishedPaths,
  },
  'swift-android': {
    headline: 'chore(deps): synchronize Skip Android materializer',
    validatePaths: validatePublishedCommitPaths,
  },
  'swift-core': {
    headline: 'chore(deps): synchronize core Swift pins',
    validatePaths: validateCorePublishedPaths,
  },
})

// Dependabot stops rebasing a branch that holds someone else's commit unless it carries this.
const COMMIT_BODY = '[dependabot skip]'

const MUTATION = `mutation ($input: CreateCommitOnBranchInput!) {
  createCommitOnBranch(input: $input) {
    commit { oid tree { oid } signature { isValid state } }
  }
}`

const git = (args, encoding = 'utf8') =>
  execFileSync('git', args, { encoding, maxBuffer: 16 * 1024 * 1024 })

export function createSignedRepairCommit([kind, headSha, tree, repository, branch]) {
  assertion(Object.hasOwn(REPAIR_KINDS, kind), `unknown repair kind: ${kind}`)
  assertion(SHA1.test(headSha) && SHA1.test(tree), 'head and tree must be full Git object ids')
  assertion(branch?.startsWith('dependabot/'), 'repair branch must be a Dependabot branch')
  const { headline, validatePaths } = REPAIR_KINDS[kind]

  // Only in-place modifications of regular files can be published: the API sets no file mode.
  const paths = parseRawGitDiff(git(['diff-tree', '-r', '-z', '--full-index', headSha, tree])).map(
    entry => entry.path,
  )
  validatePaths(paths)
  const additions = paths.map(path => ({
    path,
    contents: git(['cat-file', 'blob', `${tree}:${path}`], 'buffer').toString('base64'),
  }))

  // expectedHeadOid makes GitHub refuse the commit when the branch has moved.
  const response = execFileSync('gh', ['api', 'graphql', '--input', '-'], {
    encoding: 'utf8',
    input: JSON.stringify({
      query: MUTATION,
      variables: {
        input: {
          branch: { repositoryNameWithOwner: repository, branchName: branch },
          expectedHeadOid: headSha,
          message: { headline, body: COMMIT_BODY },
          fileChanges: { additions },
        },
      },
    }),
  })
  const commit = JSON.parse(response).data?.createCommitOnBranch?.commit
  assertion(SHA1.test(commit?.oid ?? ''), 'GitHub did not return the repair commit')
  assertion(
    commit.tree?.oid === tree,
    `repair commit ${commit.oid} does not hold the validated tree; check its file modes`,
  )
  assertion(
    commit.signature?.isValid === true,
    `GitHub did not verify the signature of repair commit ${commit.oid}`,
  )
  return commit.oid
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    process.stdout.write(`${createSignedRepairCommit(process.argv.slice(2))}\n`)
  } catch (error) {
    process.stderr.write(`::error::${error.message}\n`)
    process.exitCode = 1
  }
}
