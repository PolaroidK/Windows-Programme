const { test } = require('node:test');
const assert = require('node:assert/strict');
const { planCleanup, cleanup, githubApi, areaResolver, areasFromRules, DAY } = require('./cleanup-artifacts.cjs');
const now = Date.parse('2026-11-11T20:00:00Z');
const iso = offset => new Date(now + offset).toISOString();
const run = (id, extra = {}) => ({ id, status: 'completed', conclusion: 'success', run_attempt: 1,
  created_at: iso(-3600000 + id * 1000), run_started_at: iso(-3600000 + id * 1000), ...extra });
const artifact = (id, runId, extra = {}) => ({ id, workflow_run: { id: runId },
  created_at: iso(-1800000), expires_at: iso(DAY), ...extra });
const plan = (artifacts, runs) => planCleanup(artifacts, new Map(runs.map(r => [r.id, r])), now);

test('alle Dateien nur des neuesten erfolgreichen Builds bleiben, unabhängig vom Workflow', () => {
  assert.deepEqual(plan([artifact(1, 1), artifact(2, 2), artifact(3, 2)], [run(1), run(2)]), [1]);
});
test('neuerer fehlgeschlagener oder abgebrochener Lauf verdrängt keinen Erfolg', () => {
  assert.deepEqual(plan([artifact(1, 1), artifact(2, 2), artifact(3, 3)],
    [run(1), run(2, { conclusion: 'failure' }), run(3, { conclusion: 'cancelled' })]), [2, 3]);
});
test('laufende und wartende Artefaktübergaben bleiben auch nach einem Tag geschützt', () => {
  for (const status of ['in_progress', 'queued', 'waiting', 'pending', 'requested']) {
    assert.deepEqual(plan([artifact(1, 1, { created_at: iso(-2 * DAY) })], [run(1, { status })]), []);
  }
});
test('Tagesfrist gilt auch ohne neuen Build und mit alter längerer Ablaufzeit', () => {
  assert.deepEqual(plan([artifact(1, 1, { created_at: iso(-DAY) })],
    [run(1, { run_started_at: iso(-2 * DAY) })]), [1]);
});
test('älterer später beendeter Wiederholungslauf verdrängt keinen neueren Build', () => {
  assert.deepEqual(plan([artifact(1, 1), artifact(2, 2)], [run(1, { run_attempt: 2 }), run(2)]), [1]);
});
test('Artefakte früherer Versuche desselben Laufs werden entfernt', () => {
  assert.deepEqual(plan([artifact(1, 1, { created_at: iso(-2000000) }), artifact(2, 1)],
    [run(1, { run_attempt: 2, run_started_at: iso(-1900000) })]), [1]);
});
test('fehlende Metadaten führen vor jeder Löschung zum Abbruch', async () => {
  let deletes = 0;
  await assert.rejects(cleanup({ listArtifacts: async () => [artifact(1, 1)], getRun: async () => { throw Error('API'); },
    deleteArtifact: async () => deletes++ }, now));
  assert.equal(deletes, 0);
  assert.throws(() => plan([artifact(1, 99)], []));
});
test('neu gestarteter Wiederholungslauf wird unmittelbar vor der Löschung geschützt', async () => {
  let calls = 0, deletes = 0;
  assert.equal(await cleanup({ listArtifacts: async () => [artifact(1, 1)],
    getRun: async () => run(1, ++calls === 1 ? { conclusion: 'failure' } : { status: 'in_progress', run_attempt: 2 }),
    deleteArtifact: async () => deletes++ }, now), 0);
  assert.equal(deletes, 0);
});
test('API paginiert vollständig und verwendet ausschließlich Actions-Artefakt-Endpunkte', async () => {
  const originalFetch = global.fetch, originalToken = process.env.GITHUB_TOKEN, originalRepo = process.env.GITHUB_REPOSITORY;
  const urls = [];
  process.env.GITHUB_TOKEN = 'synthetic'; process.env.GITHUB_REPOSITORY = 'example/radio';
  global.fetch = async (url, options) => {
    urls.push([url, options.method]);
    const page = new URL(url).searchParams.get('page');
    return { ok: true, status: options.method === 'DELETE' ? 204 : 200,
      json: async () => ({ artifacts: Array.from({ length: page === '1' ? 100 : 1 }, (_, index) => artifact(index + (page === '1' ? 1 : 101), 1)) }) };
  };
  try {
    const api = await githubApi();
    assert.equal((await api.listArtifacts()).length, 101);
    await api.deleteArtifact(17);
    assert.equal(urls.length, 3);
    assert.ok(urls.every(([url]) => url.includes('/actions/artifacts')));
  } finally {
    global.fetch = originalFetch;
    if (originalToken === undefined) delete process.env.GITHUB_TOKEN; else process.env.GITHUB_TOKEN = originalToken;
    if (originalRepo === undefined) delete process.env.GITHUB_REPOSITORY; else process.env.GITHUB_REPOSITORY = originalRepo;
  }
});

test('erneut gestarteter ersetzender Erfolg schützt den bisherigen letzten Erfolg', async () => {
  let calls = 0;
  const deleted = [];
  assert.equal(await cleanup({ listArtifacts: async () => [artifact(1, 1), artifact(2, 2)],
    getRun: async id => run(id, ++calls > 2 && id === 2 ? { status: 'in_progress', conclusion: null, run_attempt: 2 } : {}),
    deleteArtifact: async id => deleted.push(id) }, now), 0);
  assert.deepEqual(deleted, []);
});
test('widersprüchliche und unvollständige Metadaten verhindern Löschentscheidungen', async () => {
  assert.throws(() => plan([artifact(1, 1)], [run(1, { run_attempt: undefined })]));
  assert.throws(() => plan([artifact(1, 1)], [run(1, { conclusion: null })]));
  assert.throws(() => plan([artifact(1, 1, { created_at: 'ungültig' })], [run(1)]));
  await assert.rejects(cleanup({ listArtifacts: async () => [artifact(1, 1)], getRun: async () => run(2) }, now));
});
test('überfällige laufende Übergaben werden geschützt und als offene Frist gemeldet', async () => {
  let deletes = 0;
  await assert.rejects(cleanup({ listArtifacts: async () => [artifact(1, 1, { created_at: iso(-2 * DAY) })],
    getRun: async () => run(1, { status: 'in_progress', conclusion: null }),
    deleteArtifact: async () => deletes++ }, now), /Tagesfrist offen/);
  assert.equal(deletes, 0);
});
test('instabile Paginierung beendet die API-Abfrage vor jeder Löschung', async () => {
  const originalFetch = global.fetch, token = process.env.GITHUB_TOKEN, repo = process.env.GITHUB_REPOSITORY;
  process.env.GITHUB_TOKEN = 'synthetic'; process.env.GITHUB_REPOSITORY = 'example/radio';
  global.fetch = async () => ({ ok: true, status: 200,
    json: async () => ({ artifacts: Array.from({ length: 100 }, (_, i) => artifact(i + 1, 1)) }) });
  try { await assert.rejects(githubApi().listArtifacts(), /Instabile Paginierung/); }
  finally {
    global.fetch = originalFetch;
    if (token === undefined) delete process.env.GITHUB_TOKEN; else process.env.GITHUB_TOKEN = token;
    if (repo === undefined) delete process.env.GITHUB_REPOSITORY; else process.env.GITHUB_REPOSITORY = repo;
  }
});

const areaOf = areaResolver(['live-studio', 'musikredaktion', 'verwaltung', 'android-radio']);
const inArea = (id, file, extra = {}) => run(id, { path: `.github/workflows/${file}.yml`, ...extra });
const planAreas = (artifacts, runs) => planCleanup(artifacts, new Map(runs.map(r => [r.id, r])), now, areaOf);

test('jeder Produktbereich behält seinen eigenen neuesten erfolgreichen Build', () => {
  assert.deepEqual(planAreas([artifact(1, 1), artifact(2, 2), artifact(3, 3), artifact(4, 4)],
    [inArea(1, 'android-radio-release-signing'), inArea(2, 'live-studio-release'),
      inArea(3, 'musikredaktion-ci'), inArea(4, 'android-radio-release-signing')]), [1]);
});
test('ein neuerer Lauf eines anderen Bereichs verdrängt keine Artefakte', () => {
  assert.deepEqual(planAreas([artifact(1, 1), artifact(2, 2)],
    [inArea(1, 'live-studio-release'), inArea(2, 'verwaltung-ci')]), []);
});
test('Workflows ohne eindeutige Bereichszuordnung verhindern jede Löschung', async () => {
  for (const file of ['repository-artifact-cleanup', 'radio-ci', 'dynamic/pages']) {
    assert.throws(() => planAreas([artifact(1, 1)], [inArea(1, file)]), /Bereichszuordnung/);
  }
  assert.throws(() => planAreas([artifact(1, 1)], [run(1)]), /Bereichszuordnung/);
  assert.throws(() => areaResolver([]), /Produktbereiche/);
  assert.throws(() => areaResolver(['../x']), /Produktbereiche/);
  let deletes = 0;
  await assert.rejects(cleanup({ listArtifacts: async () => [artifact(1, 1), artifact(2, 2)],
    getRun: async id => inArea(id, id === 1 ? 'live-studio-release' : 'unbekannt'),
    deleteArtifact: async () => deletes++ }, now, areaOf));
  assert.equal(deletes, 0);
});
test('mehrdeutige Bereichspräfixe verhindern die Zuordnung', () => {
  const resolve = areaResolver(['radio', 'radio-web']);
  assert.throws(() => resolve({ path: '.github/workflows/radio-web-ci.yml' }), /Bereichszuordnung/);
  assert.equal(resolve({ path: '.github/workflows/radio-ci.yml' }), 'radio');
});
test('die Bereichsliste stammt aus den area_rules der Regeldatei', () => {
  const fs = require('node:fs');
  const os = require('node:os');
  const path = require('node:path');
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'bereiche-'));
  try {
    const rules = path.join(directory, 'agent-rules.json');
    fs.writeFileSync(rules, JSON.stringify({ area_rules: [{ scope: 'project/radio' }, { scope: 'project/radio-web' },
      { scope: 'project/radio/app' }, { scope: '.github' }] }));
    assert.deepEqual(areasFromRules(rules), ['radio', 'radio-web']);
  } finally {
    fs.rmSync(directory, { recursive: true, force: true });
  }
});
