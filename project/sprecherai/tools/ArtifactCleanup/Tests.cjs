const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const yaml = fs.readFileSync(path.join(__dirname, '../../../.github/workflows/artifact-cleanup.yml'), 'utf8').replace(/\r\n/g, '\n');
const source = yaml.split('          script: |\n')[1].split('\n').map(line => line.replace(/^ {12}/, '')).join('\n');
const AsyncFunction = Object.getPrototypeOf(async function () {}).constructor;
const execute = new AsyncFunction('github', 'context', 'core', source);
const ago = hours => new Date(Date.now() - hours * 3600000).toISOString();
const run = (id, extra = {}) => ({ id, name: 'Build', status: 'completed', conclusion: 'success',
  created_at: ago(3 - id / 1000), run_started_at: ago(2), run_attempt: 1, head_sha: `commit-${id}`,
  head_repository: { id: 7 }, ...extra });
const artifact = (id, runId, age = 1) => ({ id, name: `file-${id}`, workflow_run: { id: runId }, created_at: ago(age), expired: false });

async function check(artifacts, runs, { active = [], current, dryRun = false } = {}) {
  const deleted = [];
  const byId = new Map(runs.map(value => [value.id, value]));
  const actions = {
    listArtifactsForRepo() {}, listWorkflowRunsForRepo() {},
    async getWorkflowRun({ run_id }) { return { data: current?.(run_id) ?? byId.get(run_id) }; },
    async deleteArtifact({ artifact_id }) { deleted.push(artifact_id); }
  };
  const github = { rest: { actions }, paginate: async fn => fn === actions.listArtifactsForRepo ? artifacts : active };
  const summary = { addHeading() { return this; }, addRaw() { return this; }, async write() {} };
  await execute(github, { repo: { owner: 'synthetic', repo: 'synthetic' }, workflow: 'Actions-Artefakte bereinigen',
    payload: { inputs: { dry_run: String(dryRun) }, repository: { id: 7 } } }, { info() {}, summary });
  return deleted;
}

test('Alle Dateien des neuesten erfolgreichen Builds bleiben erhalten', async () => {
  assert.deepEqual(await check([artifact(1, 1), artifact(2, 2), artifact(3, 2)], [run(1), run(2)]), [1]);
});
test('Ein neuerer fehlgeschlagener Build verdrängt den erfolgreichen nicht', async () => {
  assert.deepEqual(await check([artifact(1, 1), artifact(2, 2)], [run(1), run(2, { conclusion: 'failure' })]), [2]);
});
test('Laufende Builds und laufende Übergaben desselben Commits bleiben geschützt', async () => {
  assert.deepEqual(await check([artifact(1, 1), artifact(2, 2)], [run(1), run(2, { status: 'in_progress' })],
    { active: [run(3, { status: 'queued', head_sha: 'commit-1' })] }), []);
});
test('Auch der neueste erfolgreiche Build läuft nach einem Tag ab', async () => {
  assert.deepEqual(await check([artifact(1, 1, 25)], [run(1)]), [1]);
});
test('Mehr als zwei Seiten Artefakte werden vollständig verarbeitet', async () => {
  const artifacts = Array.from({ length: 225 }, (_, i) => artifact(i + 1, 1));
  assert.equal((await check(artifacts, [run(1, { conclusion: 'failure' })])).length, 225);
});
test('Ältere Laufversuche desselben Builds werden nach Abschluss entfernt', async () => {
  assert.deepEqual(await check([artifact(1, 1, 3), artifact(2, 1)], [run(1, { run_attempt: 2 })]), [1]);
});
test('Ein älterer später wiederholter Build verdrängt keinen neueren', async () => {
  assert.deepEqual(await check([artifact(1, 1), artifact(2, 2)],
    [run(1, { run_attempt: 3, run_started_at: ago(1.5) }), run(2)]), [1]);
});
test('Während der Bereinigung erneut gestartete Läufe bleiben geschützt', async () => {
  let calls = 0;
  assert.deepEqual(await check([artifact(1, 1)], [run(1, { conclusion: 'failure' })], {
    current: () => ++calls === 1 ? run(1, { conclusion: 'failure' }) : run(1, { run_attempt: 2, status: 'in_progress' })
  }), []);
});
test('Unklare Zuordnungen brechen vor einer Löschung ab', async () => {
  await assert.rejects(check([{ ...artifact(1, 1), workflow_run: null }], []), /Build-Zuordnung/);
});
test('Probelauf löscht nichts; Release-Dateien werden nie angefragt', async () => {
  assert.deepEqual(await check([artifact(1, 1, 25)], [run(1)], { dryRun: true }), []);
});
