// Collects every interface string: t('...') calls plus values translated dynamically.
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';

const DYNAMIC = [
  'Rare', 'Unlikely', 'Possible', 'Likely', 'Highly Probable',
  // permission features and actions, report datasets
  'frameworks', 'systems', 'assessments', 'evidence', 'policies', 'risks', 'plans', 'reports', 'ai', 'users', 'settings', 'audit',
  'read', 'create', 'edit', 'delete', 'tasks',
  // CPCSC level facts (backend/app/data/cpcsc.json)
  'Annual cyber security self-assessment',
  'External assessment by an accredited certification body, plus an annual affirmation',
  'Assessment by National Defence, plus an annual affirmation',
  'The program overview says 130+. The Cyber Centre publication ITSP.10.038 gives 201. Confirm with the official Level 3 documents.',
  'Insignificant', 'Minor', 'Moderate', 'Major', 'Severe', 'Low', 'Medium', 'High', 'Critical',
];

const files = (dir) => readdirSync(dir).flatMap((name) => {
  const path = join(dir, name);
  return statSync(path).isDirectory() ? files(path) : /\.tsx?$/.test(name) && !/\.test\./.test(name) ? [path] : [];
});

export function keys(src) {
  const found = new Set(DYNAMIC);
  for (const file of files(src)) {
    const code = readFileSync(file, 'utf8');
    for (const match of code.matchAll(/\bt\('((?:\\'|[^'])*)'/g)) found.add(match[1].replace(/\\'/g, "'"));
    const labels = code.match(/STATUS_LABELS[^=]*=\s*\{([\s\S]*?)\};/);
    if (labels) for (const match of labels[1].matchAll(/: '([^']+)'/g)) found.add(match[1]);
  }
  return [...found].sort();
}
