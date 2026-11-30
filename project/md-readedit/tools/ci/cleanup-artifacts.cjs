const DAY = 24 * 60 * 60 * 1000;
const ACTIVE = ['queued', 'in_progress', 'waiting', 'pending', 'requested'];

function time(value) {
  const result = Date.parse(value);
  if (!Number.isFinite(result)) throw new Error('Ungültiger Zeitstempel; keine Bereinigung.');
  return result;
}

function fingerprint(run) {
  return [run.id, run.status, run.conclusion, run.run_attempt, run.updated_at].join(':');
}

async function paginate(api, path, field) {
  const all = [];
  let total = null;
  for (let page = 1; ; page++) {
    const result = await api('GET', `${path}${path.includes('?') ? '&' : '?'}per_page=100&page=${page}`);
    if (!Array.isArray(result[field])) throw new Error('Unvollständige API-Antwort.');
    if (!Number.isSafeInteger(result.total_count) || result.total_count < 0 || (total !== null && total !== result.total_count)) throw new Error('API-Bestand geändert oder unvollständig; keine Bereinigung.');
    total = result.total_count;
    all.push(...result[field]);
    if (result[field].length < 100) {
      if (result.total_count !== all.length) {
        throw new Error('API-Liste unvollständig; keine Bereinigung.');
      }
      return all;
    }
  }
}

async function cleanup({ api, repo, ownRunId, now = Date.now(), apply = false }) {
  const base = `/repos/${repo}/actions`;
  const artifacts = await paginate(api, `${base}/artifacts`, 'artifacts');
  const runs = new Map();
  const seen = new Set();
  // Alle Metadaten zuerst lesen: Fehler erlauben keine Teilbereinigung.
  for (const artifact of artifacts) {
    const id = artifact.workflow_run?.id;
    if (!Number.isSafeInteger(id) || !Number.isSafeInteger(artifact.id)) {
      throw new Error('Artefakt ohne eindeutige Laufzuordnung.');
    }
    if (seen.has(artifact.id)) throw new Error('Doppelte Artefakt-ID; keine Bereinigung.');
    seen.add(artifact.id);
    time(artifact.created_at);
    time(artifact.expires_at);
    if (runs.has(id)) continue;
    const run = await api('GET', `${base}/runs/${id}`);
    if (run.id !== id || !Number.isSafeInteger(run.run_attempt) || run.run_attempt < 1
      || (run.status === 'completed' && !run.conclusion)) {
      throw new Error('Ungültige Laufmetadaten.');
    }
    time(run.created_at);
    time(run.run_started_at);
    const state = { run, success: null, successEnd: Infinity };
    if (run.status === 'completed') {
      let end = Infinity;
      // Ein fehlgeschlagener Wiederholungsversuch verdrängt keinen Erfolg.
      for (let attempt = run.run_attempt; attempt >= 1; attempt--) {
        const previous = attempt === run.run_attempt ? run
          : await api('GET', `${base}/runs/${id}/attempts/${attempt}`);
        if (previous.id !== id || previous.run_attempt !== attempt || previous.status !== 'completed' || !previous.conclusion) {
          throw new Error('Unklare Laufversuche; keine Bereinigung.');
        }
        time(previous.run_started_at);
        if (previous.conclusion === 'success') {
          state.success = previous;
          state.successEnd = end;
          break;
        }
        end = time(previous.run_started_at);
      }
    }
    if (state.success && Number.isFinite(state.successEnd)
      && artifacts.some(a => a.workflow_run?.id === id && time(a.created_at) === state.successEnd)) {
      throw new Error('Artefakt an unklarer Laufversuchsgrenze; keine Bereinigung.');
    }
    runs.set(id, state);
  }
  const successes = [...runs.values()].filter(({ success, successEnd, run }) => success
    && run.head_repository?.full_name?.toLowerCase() === repo.toLowerCase()
    && artifacts.some(a => a.workflow_run.id === run.id && time(a.created_at) < successEnd));
  // Ursprüngliche Laufreihenfolge statt Abschlusszeit: späte alte Reruns gewinnen nicht.
  successes.sort((a, b) => time(b.run.created_at) - time(a.run.created_at) || b.run.id - a.run.id);
  const latest = successes[0];
  const candidates = artifacts.filter(a => {
    const state = runs.get(a.workflow_run.id);
    if (state.run.status !== 'completed') return false;
    return time(a.created_at) <= now - DAY || time(a.expires_at) <= now
      || state !== latest || time(a.created_at) >= state.successEnd;
  });
  const result = { artifacts: artifacts.length, candidates: candidates.map(a => a.id), deleted: [], deferred: [] };
  if (!apply) return result;
  for (const artifact of candidates) {
    // Laufende Workflows schützen auch noch benötigte Übergaben zwischen Jobs.
    // Der eigene Bereinigungslauf ist die einzige Ausnahme.
    let busy = false;
    for (const status of ACTIVE) {
      const active = await paginate(api, `${base}/runs?status=${status}`, 'workflow_runs');
      if (active.some(run => String(run.id) !== String(ownRunId))) busy = true;
    }
    if (busy) {
      result.deferred.push(artifact.id);
      continue;
    }
    const state = runs.get(artifact.workflow_run.id);
    for (const snapshot of new Set([state, latest].filter(Boolean))) {
      const fresh = await api('GET', `${base}/runs/${snapshot.run.id}`);
      if (fingerprint(fresh) !== fingerprint(snapshot.run)) {
        throw new Error('Lauf zwischenzeitlich geändert; Bereinigung wird angehalten.');
      }
    }
    const fresh = await api('GET', `${base}/artifacts/${artifact.id}`);
    if (fresh.id !== artifact.id || fresh.workflow_run?.id !== artifact.workflow_run.id
      || fresh.created_at !== artifact.created_at || fresh.expires_at !== artifact.expires_at) {
      throw new Error('Artefakt zwischenzeitlich geändert; Bereinigung wird angehalten.');
    }
    await api('DELETE', `${base}/artifacts/${artifact.id}`);
    result.deleted.push(artifact.id);
  }
  return result;
}

async function main() {
  const repo = process.env.GITHUB_REPOSITORY;
  const token = process.env.GH_TOKEN;
  if (!/^[\w.-]+\/[\w.-]+$/.test(repo || '') || !token) throw new Error('Repository oder Token fehlt.');
  const api = async (method, path) => {
    const response = await fetch(`https://api.github.com${path}`, {
      method,
      headers: { Authorization: `Bearer ${token}`, Accept: 'application/vnd.github+json', 'X-GitHub-Api-Version': '2022-11-28' },
    });
    if (!response.ok) throw new Error(`GitHub API: HTTP ${response.status}; Bereinigung angehalten.`);
    return response.status === 204 ? null : response.json();
  };
  console.log(JSON.stringify(await cleanup({ api, repo, ownRunId: process.env.GITHUB_RUN_ID, apply: process.argv.includes('--apply') })));
}

module.exports = { cleanup };
if (require.main === module) main().catch(error => { console.error(error.message); process.exitCode = 1; });
