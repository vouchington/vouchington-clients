import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { describe, it } from 'node:test'
import { readAllNativeWorkflows } from './native-workflows.mjs'

const workflow = readAllNativeWorkflows()

describe('native CI failure diagnostics', () => {
  it('keeps failed launch xcresults long enough to investigate', () => {
    const diagnostics = readFileSync(
      new URL('../.github/actions/ios-launch-diagnostics/action.yml', import.meta.url),
      'utf8',
    )
    assert.match(diagnostics, /retention-days: 7/u)
    for (const name of ['macos']) {
      assert.match(
        workflow,
        new RegExp(
          `name: ${name}-launch-diagnostics-[^\\n]*\\n(?:(?!retention-days)[^\\n]*\\n)*\\s+retention-days: 7`,
          'u',
        ),
      )
    }
  })

  it('resolves macOS packages through the retrying action without wiping the clones', () => {
    assert.doesNotMatch(workflow, /rm -rf "\$XCODE_DERIVED_DATA" "\$SWIFT_PACKAGE_CLONES"/u)
    assert.match(
      workflow,
      /uses: \.\/\.github\/actions\/resolve-swift-packages\n\s+with:\n\s+platform: macOS\n\s+source-root: candidate-clients\n(?:\s+#.*\n)*\s+clones-dir: \$\{\{ github\.workspace \}\}\/candidate-clients\/swift-clients\/apps\/macOS\/\.build\/SourcePackages\n/u,
    )
  })
})
