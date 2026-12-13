import assert from 'node:assert/strict'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { test } from 'node:test'
import { nativePlan } from '../scripts/native-test-plan.mjs'

test('CI selects every test importing a changed namespace beyond the pre-push cap', t => {
  const root = mkdtempSync(join(tmpdir(), 'native-plan-'))
  t.after(() => rmSync(root, { recursive: true, force: true }))
  const write = (file, source) => writeFileSync(join(root, file), source)
  const config = readFileSync('.no-mistakes.yml', 'utf8')
  write(
    '.no-mistakes.yml',
    `tests:
  dotnet:
    projects:
      core:
        project: Core/Core.csproj
      tests:
        project: Tests/Tests.csproj
        test: true
${config.slice(config.indexOf('test_plan:'))}`,
  )
  mkdirSync(join(root, 'Core'))
  mkdirSync(join(root, 'Tests'))
  write('Core/Core.csproj', '<Project Sdk="Microsoft.NET.Sdk" />')
  write(
    'Tests/Tests.csproj',
    '<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><ProjectReference Include="../Core/Core.csproj" /></ItemGroup></Project>',
  )
  write('Core/Feed.cs', 'namespace Product.Core;\npublic class Feed {}')
  const files = Array.from({ length: 20 }, (_, i) => {
    const file = `Tests/Feed${i}Tests.cs`
    write(
      file,
      `using Product.Core;
namespace Product.Tests;
public class Feed${i}Tests { [Fact] public void Reads() { _ = new Feed(); } }`,
    )
    return file
  })
  const plan = nativePlan('dotnet', 'Tests', ['--root', root, '--changed-file', 'Core/Feed.cs'])
  assert.deepEqual(plan.warnings, [])
  assert.equal(plan.fallback_triggered, false)
  assert.deepEqual(new Set(plan.selected_tests.map(test => test.test_file)), new Set(files))
})
