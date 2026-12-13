import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { test } from 'node:test'
import { select, testFilter } from '../scripts/native-test-plan.mjs'
import { nativeJobBlock } from './native-workflows.mjs'

const reasons = [{ changed_file: 'source' }]
const plan = {
  changed_files: ['source'],
  fallback_triggered: false,
  warnings: [],
  selected_tests: [{ test_file: 'Tests/Suite.swift', reasons }],
}
const swift = (changes, source = 'final class FeedTests: XCTestCase {}') =>
  testFilter({ ...plan, ...changes }, 'swift', 'Tests', () => source)

test('filters XCTest classes and extensions, including multiple declarations per file', () => {
  const pattern = new RegExp(
    swift(
      {},
      'extension FeedTests {}\nfinal class NewsSpecs: XCTestCase {}\nprivate extension Module.Helper {}',
    ),
    'u',
  )
  assert.notEqual(pattern.source, '(?:)')
  assert.ok(pattern.test('VouchaCoreTests.FeedTests/testFeed'))
  assert.ok(pattern.test('VouchaUITests.NewsSpecs/testNews'))
  assert.ok(!pattern.test('VouchaUITests.OtherNewsSpecs/testNews'))
})

test('forms a VSTest disjunction of class names', () => {
  assert.equal(
    testFilter(
      { ...plan, selected_tests: [{ test_file: 'Tests/Suite.cs', reasons }] },
      'dotnet',
      'Tests',
      () =>
        'public sealed class ATests {}\npublic partial class BSpecs { T Decode<T>() where T : class => Read<T>(); string source = "public class Page"; }',
    ),
    'FullyQualifiedName~.ATests.|FullyQualifiedName~.BSpecs.',
  )
})

test('an untraced XAML change alongside a traced view model requires the full suite', () => {
  const source = 'Core/FeedViewModel.cs'
  assert.equal(
    testFilter(
      {
        ...plan,
        changed_files: [source, 'App/ImportExportPage.xaml'],
        selected_tests: [{ test_file: 'Tests/FeedTests.cs', reasons: [{ changed_file: source }] }],
      },
      'dotnet',
      'Tests',
      () => 'class FeedTests {}',
    ),
    '',
  )
})

test('only unchanged Swift helpers may be skipped alongside a test', () => {
  const helper = 'Tests/StoryFixture.swift'
  const filter = changed_files =>
    testFilter(
      {
        ...plan,
        changed_files,
        selected_tests: [...plan.selected_tests, { test_file: helper, reasons }],
      },
      'swift',
      'Tests',
      file => (file === helper ? 'struct StoryFixture {}' : 'class FeedTests {}'),
    )
  assert.equal(filter(['source']), '[.](FeedTests)/')
  assert.equal(filter(['source', helper]), '')
})

test('uncertain plans leave the original suite intact', () => {
  for (const changes of [
    { fallback_triggered: true },
    { warnings: ['partial'] },
    { changed_files: [] },
    { selected_tests: [] },
    { selected_tests: [{ test_file: 'Tests/../Other.swift', reasons }] },
  ]) {
    assert.equal(swift(changes), '')
  }
  assert.equal(swift({}, 'struct Helper {}'), '')
  assert.equal(swift({}, 'class FeedTests {} class Café: XCTestCase {}'), '')
  assert.equal(swift({}, 'class FeedTests {} @Test func feed() {}'), '')
  assert.equal(swift({}, '@Suite struct Other {}'), '')
})

test('plans only on PRs and queue candidates and passes filters as data', () => {
  const action = readFileSync('.github/actions/native-test-plan/action.yml', 'utf8')
  assert.match(
    action,
    /github.event_name == 'pull_request' \|\| github.event_name == 'merge_group'/u,
  )
  for (const job of [
    'test-swift-core',
    'test-swift-core-linux',
    'test-swift-ui',
    'dotnet-portable',
    'dotnet-maui-tests',
  ]) {
    assert.match(
      nativeJobBlock(job),
      /uses: .\/.github\/actions\/native-test-plan[\s\S]*base-sha: .*base-sha[\s\S]*head-sha: .*revision-sha[\s\S]*NATIVE_TEST_FILTER/u,
    )
  }
})

test('keeps the event base and honors a contract change earlier in the queue', () => {
  const env = {
    GITHUB_EVENT_NAME: 'merge_group',
    BASE_SHA: 'b'.repeat(40),
    HEAD_SHA: 'c'.repeat(40),
    FRAMEWORK: 'swift',
    SCOPE: 'Tests',
  }
  const main = 'a'.repeat(40)
  const calls = []
  const run = combined =>
    select(
      env,
      (_, base) => {
        calls.push(base)
        return base === main ? combined : plan
      },
      () => main,
      file => (file.includes('Earlier') ? 'class EarlierTests {}' : 'class EntryTests {}'),
    )
  assert.equal(
    run({ ...plan, changed_files: ['contracts/vouchington.json'], fallback_triggered: true }),
    '',
  )
  assert.deepEqual(calls, [env.BASE_SHA, main])
  assert.equal(run({ ...plan, changed_files: ['source', 'untraced'] }), '')
  assert.equal(
    run({ ...plan, selected_tests: [{ test_file: 'Tests/Earlier.swift', reasons }] }),
    '[.](EntryTests|EarlierTests)/',
  )
})
