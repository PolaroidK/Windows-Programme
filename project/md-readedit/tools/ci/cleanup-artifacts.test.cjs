const { test } = require('node:test');
const assert = require('node:assert/strict');
const { cleanup } = require('./cleanup-artifacts.cjs');

const now = Date.parse('2026-11-12T12:00:00Z');
const stamp = hours => new Date(now - hours * 3600000).toISOString();
const run = (id, hours, extra = {}) => ({ id, created_at: stamp(hours), run_started_at: stamp(hours),
  updated_at: stamp(0), run_attempt: 1, status: 'completed', conclusion: 'success',
  head_repository: { full_name: 'test/repo' }, ...extra });
const artifact = (id, runId, hours = 1) => ({ id, workflow_run: { id: runId },
  created_at: stamp(hours), expires_at: stamp(-20) });

test('Geänderte Gesamtzahl zwischen API-Seiten verhindert jede Löschung', async () => {
  const api = async (_method, path) => path.includes('page=2')
    ? { total_count: 100, artifacts: [] }
    : { total_count: 101, artifacts: Array.from({ length: 100 }, (_, i) => artifact(i + 1, 1)) };
  await assert.rejects(cleanup({ api, repo: 'test/repo', now }), /API-Bestand/);
});

test('Doppelte Artefaktkennungen verhindern jede Löschung', async () => {
  const f = fixture([artifact(1, 1), artifact(1, 1)], { 1: run(1, 3) });
  await assert.rejects(f.execute(), /Doppelte Artefakt-ID/);
  assert.deepEqual(f.deleted, []);
});

test('Fehlender Abschluss eines historischen Versuchs verhindert jede Löschung', async () => {
  const f = fixture([artifact(1, 1, 3)],
    { 1: run(1, 4, { run_attempt: 2, run_started_at: stamp(2), conclusion: 'failure' }) },
    { attempts: { '1:1': run(1, 4, { conclusion: null }) } });
  await assert.rejects(f.execute(), /Unklare Laufversuche/);
  assert.deepEqual(f.deleted, []);
});

function fixture(artifacts, runs, { active = [], attempts = {}, change, fail } = {}) {
  const deleted = [];
  const api = async (method, path) => {
    if (fail?.(path)) throw new Error('API nicht erreichbar');
    if (method === 'DELETE') { deleted.push(Number(path.split('/').pop())); return null; }
    const url = new URL(path, 'https://example.test');
    const page = Number(url.searchParams.get('page') || 1);
    if (url.pathname.endsWith('/artifacts')) return { total_count: artifacts.length, artifacts: artifacts.slice((page - 1) * 100, page * 100) };
    if (url.pathname.endsWith('/runs')) return { total_count: active.filter(r => r.status === url.searchParams.get('status')).length, workflow_runs: active.filter(r => r.status === url.searchParams.get('status')).slice((page - 1) * 100, page * 100) };
    const attempt = path.match(/runs\/(\d+)\/attempts\/(\d+)$/);
    if (attempt) return attempts[`${attempt[1]}:${attempt[2]}`];
    const match = path.match(/runs\/(\d+)$/);
    if (match) return change?.(runs[match[1]], deleted) || runs[match[1]];
    return artifacts.find(a => a.id === Number(path.split('/').pop()));
  };
  return { deleted, execute: (apply = true) => cleanup({ api, repo: 'test/repo', now, ownRunId: 999, apply }) };
}

test('Alle Dateien des neuesten Erfolgs bleiben; ältere, fehlgeschlagene und abgebrochene Läufe entfallen', async () => {
  const f = fixture([artifact(1, 1), artifact(2, 2), artifact(3, 2), artifact(4, 3), artifact(5, 4)],
    { 1: run(1, 4), 2: run(2, 3), 3: run(3, 2, { conclusion: 'failure' }), 4: run(4, 1, { conclusion: 'cancelled' }) });
  await f.execute(); assert.deepEqual(f.deleted, [1, 4, 5]);
});

test('Später abgeschlossener alter Rerun verdrängt keinen neueren Build', async () => {
  const f = fixture([artifact(1, 1), artifact(2, 2)], { 1: run(1, 4, { run_attempt: 2, run_started_at: stamp(1) }), 2: run(2, 2) });
  await f.execute(); assert.deepEqual(f.deleted, [1]);
});

test('Ein erfolgreicher Fork-Lauf verdrängt keinen eigenen vollständigen Build', async () => {
  const f = fixture([artifact(1, 1), artifact(2, 2)],
    { 1: run(1, 3), 2: run(2, 2, { head_repository: { full_name: 'fork/repo' } }) });
  await f.execute(); assert.deepEqual(f.deleted, [2]);
});

test('Fehlgeschlagener Rerun erhält den vorherigen vollständigen Erfolg', async () => {
  const f = fixture([artifact(1, 1, 3), artifact(2, 1, 1)],
    { 1: run(1, 4, { run_attempt: 2, run_started_at: stamp(2), conclusion: 'failure' }) },
    { attempts: { '1:1': run(1, 4) } });
  await f.execute(); assert.deepEqual(f.deleted, [2]);
});

test('Erfolgreicher Teil-Rerun erhält auch benötigte Dateien früherer Jobs', async () => {
  const f = fixture([artifact(1, 1, 3), artifact(2, 1, 1)], { 1: run(1, 4, { run_attempt: 2, run_started_at: stamp(2) }) });
  await f.execute(); assert.deepEqual(f.deleted, []);
});

test('Gleiche Zeitstempel an einer Rerun-Grenze erlauben keine unsichere Zuordnung', async () => {
  const f = fixture([artifact(1, 1, 2)],
    { 1: run(1, 4, { run_attempt: 2, run_started_at: stamp(2), conclusion: 'failure' }) },
    { attempts: { '1:1': run(1, 4) } });
  await assert.rejects(f.execute(), /Laufversuchsgrenze/);
  assert.deepEqual(f.deleted, []);
});

test('Tagesfrist gilt für den jüngsten Erfolg und alte Ablaufdaten', async () => {
  const f = fixture([artifact(1, 1, 25)], { 1: run(1, 26) });
  await f.execute(); assert.deepEqual(f.deleted, [1]);
});

test('Mehr als 100 Artefakte werden vollständig verarbeitet; API-Reihenfolge ist ohne Bedeutung', async () => {
  const items = Array.from({ length: 103 }, (_, i) => artifact(i + 1, i === 0 ? 2 : 1));
  const f = fixture(items, { 1: run(1, 3), 2: run(2, 2) });
  await f.execute(); assert.equal(f.deleted.length, 102); assert.ok(!f.deleted.includes(1));
});

test('Laufende Builds und Übergaben bleiben geschützt, auch auf späteren API-Seiten', async () => {
  const active = Array.from({ length: 101 }, (_, i) => ({ id: i === 100 ? 7 : 999, status: 'in_progress' }));
  const f = fixture([artifact(1, 1, 30)], { 1: run(1, 31) }, { active });
  const result = await f.execute(); assert.deepEqual(f.deleted, []); assert.deepEqual(result.deferred, [1]);
});

test('Artefakte eines laufenden Reruns werden auch nach Tagesfrist nicht entfernt', async () => {
  const f = fixture([artifact(1, 1, 30)], { 1: run(1, 31, { status: 'in_progress', conclusion: null }) });
  await f.execute(); assert.deepEqual(f.deleted, []);
});

test('Metadatenfehler und unklare Zuordnung verhindern jede Löschung', async () => {
  for (const bad of [{ ...artifact(1, 1), workflow_run: null }, artifact(1, 1)]) {
    const f = fixture([bad], { 1: run(1, 2) }, { fail: path => path.endsWith('/runs/1') });
    await assert.rejects(f.execute()); assert.deepEqual(f.deleted, []);
  }
});

test('Zwischenzeitlich gestarteter Rerun stoppt die Bereinigung', async () => {
  let reads = 0;
  const f = fixture([artifact(1, 1, 30)], { 1: run(1, 31) }, { change: original => ++reads > 1 ? { ...original, status: 'queued' } : original });
  await assert.rejects(f.execute(), /zwischenzeitlich/); assert.deepEqual(f.deleted, []);
});

test('Standardmodus ist schreibfrei', async () => {
  const f = fixture([artifact(1, 1, 30)], { 1: run(1, 31) });
  const result = await f.execute(false); assert.deepEqual(result.candidates, [1]); assert.deepEqual(f.deleted, []);
});

test('Abgeschnittene API-Listen und fehlende Abschlussmetadaten erlauben keine Löschung', async () => {
  await assert.rejects(cleanup({ repo: 'test/repo', now, apply: true,
    api: async () => ({ artifacts: [artifact(1, 1)], total_count: 2 }) }), /unvollständig/);
  const f = fixture([artifact(1, 1, 30)], { 1: run(1, 31, { conclusion: null }) });
  await assert.rejects(f.execute(), /Laufmetadaten/);
  assert.deepEqual(f.deleted, []);
});
