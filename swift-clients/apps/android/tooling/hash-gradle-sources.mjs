import { createHash } from 'node:crypto'
import { readFileSync, readdirSync, statSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { pathToFileURL } from 'node:url'

const inputs = [
  'swift-clients/apps/android',
  'swift-clients/core',
  'swift-clients/ui',
  'swift-clients/test-support',
  'swift-clients/tooling',
  'contracts/vouchington.json',
  '.mise.toml',
  '.github/actions/prepare-android-archives',
  '.github/actions/setup-mise-toolchain',
  '.github/actions/setup-mise',
  '.github/workflows/native-contract-tests.yml',
  '.github/workflows/native-android.yml',
]
const excluded = new Set(['swift-clients/core/Tests', 'swift-clients/ui/Tests'])

export function hashGradleInputs(root) {
  const hash = createHash('sha256')
  function visit(path) {
    if (excluded.has(path)) return
    const file = join(root, path)
    if (statSync(file).isDirectory()) {
      for (const entry of readdirSync(file).sort()) visit(join(path, entry))
    } else {
      hash.update(path).update('\0')
      hash.update(createHash('sha256').update(readFileSync(file)).digest())
    }
  }
  for (const input of inputs) visit(input)
  return hash.digest('hex')
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  console.log(hashGradleInputs(resolve(import.meta.dirname, '../../../..')))
}
