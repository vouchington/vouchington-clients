import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'

import { jobBlock } from './workflow-job-block.mjs'

const workflowsRoot = new URL('../.github/workflows/', import.meta.url)

// The entry workflow keeps the gate and the portable jobs. Each platform
// build/smoke group lives in a reusable workflow it calls with `workflow_call`.
export const entryWorkflowFile = 'native-contract-tests.yml'

export const reusableWorkflowFiles = Object.freeze([
  'native-swift-ui.yml',
  'native-swift-periphery.yml',
  'native-android.yml',
  'native-apple-apps.yml',
  'native-dotnet-apps.yml',
])

export const nativeWorkflowFiles = Object.freeze([entryWorkflowFile, ...reusableWorkflowFiles])

export function readWorkflowFile(file) {
  assert.ok(nativeWorkflowFiles.includes(file), `${file} is not a native workflow file`)
  return readFileSync(new URL(file, workflowsRoot), 'utf8')
}

export function readEntryWorkflow() {
  return readWorkflowFile(entryWorkflowFile)
}

// `name` is a reusable workflow file name, with or without `.yml`.
export function readReusableWorkflow(name) {
  const file = name.endsWith('.yml') ? name : `${name}.yml`
  assert.ok(reusableWorkflowFiles.includes(file), `${file} is not a reusable native workflow`)
  return readWorkflowFile(file)
}

// Job ids declared by a workflow, in file order.
export function jobIds(workflow) {
  const jobsStart = workflow.search(/^jobs:/mu)
  assert.notEqual(jobsStart, -1, 'workflow has no jobs: key')
  return [...workflow.slice(jobsStart).matchAll(/^ {2}([A-Za-z0-9_-]+):/gmu)].map(match => match[1])
}

// The native workflow file that declares `job`.
export function workflowFileForJob(job) {
  const files = nativeWorkflowFiles.filter(file => jobIds(readWorkflowFile(file)).includes(job))
  assert.equal(files.length, 1, `job ${job} must be declared by exactly one native workflow`)
  return files[0]
}

// Full text of the native workflow file that declares `job`.
export function workflowTextForJob(job) {
  return readWorkflowFile(workflowFileForJob(job))
}

// The job's own block, from whichever native workflow file declares it.
export function nativeJobBlock(job) {
  return jobBlock(workflowTextForJob(job), job)
}

// Every native workflow file as text, keyed by file name.
export function readNativeWorkflows() {
  return Object.fromEntries(nativeWorkflowFiles.map(file => [file, readWorkflowFile(file)]))
}

// Every native workflow file joined, for assertions about the native CI as a whole.
export function readAllNativeWorkflows() {
  return nativeWorkflowFiles.map(readWorkflowFile).join('\n')
}

// Jobs in the entry workflow read `needs.verify.outputs.*`; the same jobs moved into reusable
// workflows read the matching `inputs.*` their caller passes. Count either spelling.
export function countCandidateInput(workflow, input) {
  return [...new Set([input, input.replaceAll('needs.verify.outputs.', 'inputs.')])].reduce(
    (total, variant) => total + workflow.split(variant).length - 1,
    0,
  )
}
