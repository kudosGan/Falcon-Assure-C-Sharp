// Local load test against a demo-seeded API. It adds comments, so run it on demo data only.
//   node scripts/loadtest.mjs [apiBaseUrl]
// "users" mode: each virtual user opens a page, reads it for about 5 seconds, then opens another.
// "flat out" mode: no pauses, to find the highest rate of page views.
const base = process.argv[2] ?? 'http://127.0.0.1:8190';
const seconds = Number(process.env.STEP_SECONDS ?? 30);
const password = 'Demo-Falcon-2026!';

async function signIn(name) {
  const response = await fetch(`${base}/api/auth/login`, {
    method: 'POST', headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ email: `${name}@northwind.example`, password }),
  });
  if (!response.ok) throw new Error(`sign-in ${name}: ${response.status} ${await response.text()}`);
  const cookie = response.headers.getSetCookie()[0].split(';')[0];
  return { cookie, csrf: (await response.json()).csrf_token };
}

// Signing in is rate limited (20 a minute per address), so the virtual users share a few sessions.
const sessions = [];
for (const name of ['admin', 'manager', 'admin', 'manager', 'admin', 'manager']) sessions.push(await signIn(name));

const get = async (session, path) =>
  (await fetch(base + path, { headers: { cookie: session.cookie } })).json();
const systems = await get(sessions[0], '/api/systems');
const assessments = [];
for (const system of systems) {
  assessments.push(...(await get(sessions[0], `/api/systems/${system.id}/assessments`)).map((a) => a.id));
}
const pick = (list) => list[Math.floor(Math.random() * list.length)];

// What the web app asks for on each screen, and how often the screen is opened.
const pages = [
  [20, () => ['/api/me', '/api/dashboard', '/api/notifications']],
  [15, () => ['/api/systems']],
  [20, () => { const id = pick(systems).id; return [`/api/systems/${id}`, `/api/systems/${id}/assessments`, `/api/systems/${id}/workflow`]; }],
  [20, () => [`/api/assessments/${pick(assessments)}`]],
  [10, () => ['/api/risks', '/api/risk-dashboard']],
  [8, () => ['/api/plans']],
  [7, () => ['COMMENT']],
];
const total = pages.reduce((sum, [weight]) => sum + weight, 0);
const nextPage = () => {
  let at = Math.random() * total;
  return pages.find(([weight]) => (at -= weight) < 0)[1]();
};

const label = (path) => path.replace(/\/\d+/g, '/{id}');

async function step(users, think) {
  const times = [], pageTimes = [], errors = new Map(), byPath = new Map();
  const end = Date.now() + seconds * 1000;
  const request = async (session, path) => {
    const comment = path === 'COMMENT';
    const url = comment ? `/api/assessments/${pick(assessments)}/comments` : path;
    const started = performance.now();
    let problem;
    try {
      const response = await fetch(base + url, {
        method: comment ? 'POST' : 'GET',
        headers: { cookie: session.cookie, ...(comment && { 'x-csrf-token': session.csrf, 'content-type': 'application/json' }) },
        body: comment ? JSON.stringify({ body: 'load test' }) : undefined,
        signal: AbortSignal.timeout(30_000),
      });
      await response.arrayBuffer();
      if (!response.ok) problem = String(response.status);
    } catch (error) {
      problem = error.name === 'TimeoutError' ? 'timeout' : (error.cause?.code ?? error.name);
    }
    const took = performance.now() - started;
    times.push(took);
    const name = comment ? 'POST comment' : label(path);
    if (!byPath.has(name)) byPath.set(name, []);
    byPath.get(name).push(took);
    if (problem) errors.set(problem, (errors.get(problem) ?? 0) + 1);
  };
  const user = async (number) => {
    const session = sessions[number % sessions.length];
    if (think) await new Promise((done) => setTimeout(done, Math.random() * think));
    while (Date.now() < end) {
      const started = performance.now();
      await Promise.all(nextPage().map((path) => request(session, path)));
      pageTimes.push(performance.now() - started);
      if (think) await new Promise((done) => setTimeout(done, think * (0.5 + Math.random())));
    }
  };
  const started = Date.now();
  await Promise.all(Array.from({ length: users }, (_, i) => user(i)));
  const elapsed = (Date.now() - started) / 1000;
  const at = (list, p) => Math.round(list.sort((a, b) => a - b)[Math.min(list.length - 1, Math.floor(list.length * p))]);
  const failed = [...errors.values()].reduce((a, b) => a + b, 0);
  console.log(`${String(users).padStart(5)} users | ${(times.length / elapsed).toFixed(0).padStart(5)} requests/s | ` +
    `page p50 ${at(pageTimes, 0.5)} ms, p95 ${at(pageTimes, 0.95)} ms, p99 ${at(pageTimes, 0.99)} ms | ` +
    `failed ${failed} of ${times.length}${failed ? ' ' + JSON.stringify(Object.fromEntries(errors)) : ''}`);
  return [...byPath].map(([name, list]) => [name, at(list, 0.5), at(list, 0.95), list.length]);
}

console.log(`${systems.length} systems, ${assessments.length} assessments, ${seconds} s per step`);
const wanted = (process.env.MODE ?? 'both');
if (wanted !== 'flat') {
  console.log('\nusers mode (about 5 s between pages)');
  for (const users of (process.env.USERS ?? '50,100,250,500,1000').split(',').map(Number)) await step(users, 5000);
}
if (wanted !== 'users') {
  console.log('\nflat out (no pauses)');
  let slowest;
  for (const users of (process.env.FLAT ?? '1,10,50,100,200').split(',').map(Number)) {
    const paths = await step(users, 0);
    if (users === 10) slowest = paths;
  }
  if (slowest) {
    console.log('\nper request at 10 flat-out users (p50 / p95 ms)');
    for (const [name, p50, p95] of slowest.sort((a, b) => b[1] - a[1])) console.log(`  ${name.padEnd(36)} ${p50} / ${p95}`);
  }
}
