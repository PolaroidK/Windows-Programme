// Ausschließlich Actions-Metadaten lesen; keine Artefakte herunterladen oder Release-Dateien ändern.
'use strict';
const DAY = 24 * 60 * 60 * 1000;
function timestamp(value) {
  const result = Date.parse(value);
  if (!Number.isFinite(result)) throw new Error('Ungültiger Zeitstempel in Actions-Metadaten.');
  return result;
}

// Ordnet jeden Lauf über das Präfix seiner Workflow-Datei genau einem Produktbereich zu,
// etwa .github/workflows/live-studio-release.yml → live-studio.
function areaResolver(areas) {
  const names = [...new Set(areas)];
  if (!names.length || names.some(name => !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(name))) {
    throw new Error('Ungültige Liste der Produktbereiche.');
  }
  return run => {
    const file = /^\.github\/workflows\/([^/]+)\.ya?ml$/.exec(run.path || '')?.[1];
    const matches = file ? names.filter(name => file.startsWith(`${name}-`)) : [];
    if (matches.length !== 1) throw new Error('Workflow ohne eindeutige Bereichszuordnung; keine Löschung.');
    return matches[0];
  };
}

// Bereiche sind die area_rules-Geltungsbereiche project/<bereich> der Regeldatei im Repository-Stamm.
function areasFromRules(rulesPath) {
  const rules = JSON.parse(require('node:fs').readFileSync(rulesPath, 'utf8'));
  return rules.area_rules.map(area => /^project\/([^/]+)$/.exec(area.scope)?.[1]).filter(Boolean);
}

// Ohne areaOf bildet das ganze Repository eine einzige Bereinigungseinheit.
function planCleanup(artifacts, runs, now = Date.now(), areaOf = () => '.') {
  const seen = new Set();
  const entries = artifacts.map(artifact => {
    const run = runs.get(artifact.workflow_run?.id);
    if (!Number.isSafeInteger(artifact.id) || seen.has(artifact.id) || !run
      || run.id !== artifact.workflow_run.id || !Number.isSafeInteger(run.run_attempt)
      || run.run_attempt < 1 || !run.status || (run.status === 'completed' && !run.conclusion)) {
      throw new Error('Artefakt ohne eindeutig bestätigte Laufzuordnung.');
    }
    seen.add(artifact.id);
    timestamp(artifact.created_at); timestamp(run.created_at); timestamp(run.run_started_at);
    if (artifact.expires_at) timestamp(artifact.expires_at);
    return { artifact, run, area: areaOf(run) };
  });
  const newest = new Map();
  const successful = entries.filter(({ artifact, run }) => run.status === 'completed'
    && run.conclusion === 'success' && timestamp(artifact.created_at) >= timestamp(run.run_started_at));
  successful.sort((a, b) => timestamp(b.run.created_at) - timestamp(a.run.created_at) || b.run.id - a.run.id);
  for (const { run, area } of successful) if (!newest.has(area)) newest.set(area, run.id);
  return entries.filter(({ artifact, run, area }) => {
    // Ein vollständiger Workflow schließt seine Matrix und die Veröffentlichung/Übergabe ein.
    if (run.status !== 'completed') return false;
    const expired = artifact.expired || now - timestamp(artifact.created_at) >= DAY
      || (artifact.expires_at && timestamp(artifact.expires_at) <= now);
    const oldAttempt = timestamp(artifact.created_at) < timestamp(run.run_started_at);
    return expired || oldAttempt || run.conclusion !== 'success' || run.id !== newest.get(area);
  }).map(({ artifact }) => artifact.id);
}

async function cleanup(api, now = Date.now(), areaOf) {
  const artifacts = await api.listArtifacts();
  const runs = new Map();
  async function refresh() {
    for (const artifact of artifacts) {
      const id = artifact.workflow_run?.id;
      if (!Number.isSafeInteger(id)) throw new Error('Laufkennung fehlt.');
      const run = await api.getRun(id);
      if (run.id !== id) throw new Error('Widersprüchliche Laufkennung.');
      runs.set(id, run);
    }
  }
  await refresh(); // Fehler vor der ersten Löschung erkennen.
  const planned = planCleanup(artifacts, runs, now, areaOf);
  let removed = 0;
  for (const id of planned) {
    // Auch der ersetzende Erfolg kann inzwischen erneut gestartet worden sein.
    await refresh();
    if (!planCleanup(artifacts, runs, now, areaOf).includes(id)) continue;
    await api.deleteArtifact(id);
    removed++;
  }
  const blocked = artifacts.filter(artifact => now - timestamp(artifact.created_at) >= DAY
    && runs.get(artifact.workflow_run.id)?.status !== 'completed');
  if (blocked.length) throw new Error(`${blocked.length} überfällige laufende Artefaktübergaben geschützt; Tagesfrist offen.`);
  return removed;
}

function githubApi() {
  const repository = process.env.GITHUB_REPOSITORY, token = process.env.GITHUB_TOKEN;
  if (!/^[A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+$/.test(repository || '') || !token) throw new Error('Actions-Kontext fehlt.');
  const base = `${process.env.GITHUB_API_URL || 'https://api.github.com'}/repos/${repository}/actions`;
  async function request(suffix, method = 'GET') {
    const response = await fetch(base + suffix, { method, headers: {
      Authorization: `Bearer ${token}`, Accept: 'application/vnd.github+json', 'X-GitHub-Api-Version': '2026-03-10',
    }, signal: AbortSignal.timeout(30_000) });
    if (!response.ok) throw new Error(`Actions-API: HTTP ${response.status}`);
    return response.status === 204 ? null : response.json();
  }
  return {
    async listArtifacts() {
      const all = [], ids = new Set();
      for (let page = 1; ; page++) {
        const result = await request(`/artifacts?per_page=100&page=${page}`);
        if (!Array.isArray(result.artifacts)) throw new Error('Ungültige Artefaktliste.');
        for (const artifact of result.artifacts) {
          if (!Number.isSafeInteger(artifact.id) || ids.has(artifact.id)) throw new Error('Instabile Paginierung; keine Löschung.');
          ids.add(artifact.id); all.push(artifact);
        }
        if (result.artifacts.length < 100) return all;
      }
    },
    getRun: id => request(`/runs/${id}`),
    deleteArtifact: id => request(`/artifacts/${id}`, 'DELETE'),
  };
}
if (require.main === module) Promise.resolve().then(() => {
  const rules = require('node:path').resolve(__dirname, '../../agent-rules.json');
  return cleanup(githubApi(), Date.now(), areaResolver(areasFromRules(rules)));
})
  .then(count => console.log(`${count} ältere Actions-Artefakte entfernt.`))
  .catch(error => { console.error(error.message); process.exitCode = 1; });
module.exports = { DAY, planCleanup, cleanup, githubApi, areaResolver, areasFromRules };
