import assert from 'node:assert/strict'
import { resolve } from 'node:path'
import test from 'node:test'

import { loadRules, matchRule } from 'coverage-check/dist/src/rules.mjs'

const rules = loadRules(resolve(import.meta.dirname, '../.coverage-rules.yml'))

for (const changedPath of [
  'swift-clients/apps/Voucha/App.swift',
  'swift-clients/core/Package.swift',
  'swift-clients/core/Tests/VouchaIntegrationTests/Example.swift',
  'swift-clients/ui/Tests/VouchaUITests/NativeChatFoundationModelsPinnedSDKAdmissionTests.swift',
  'swift-clients/core/Tests/VouchaCoreTests/ApiFixtureCoverage.Example.swift',
]) {
  test(`Swift patch coverage exempts ${changedPath}`, () => {
    assert.equal(matchRule(changedPath, rules)?.patch_coverage_min, 0)
  })
}

test('other Swift tests and sources stay at 90%', () => {
  assert.equal(
    matchRule(
      'swift-clients/ui/Tests/VouchaUITests/NativeChatFoundationModelsAdmissionTests.swift',
      rules,
    )?.patch_coverage_min,
    90,
  )
  assert.equal(
    matchRule('swift-clients/core/Sources/VouchaCore/Example.swift', rules)?.patch_coverage_min,
    90,
  )
})
