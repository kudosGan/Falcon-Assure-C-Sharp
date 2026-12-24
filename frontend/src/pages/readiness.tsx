import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { api } from '../api/client';
import { t } from '../i18n';
import { useSession } from '../session';
import { Button, Card, Form, Heading, useAction, useGet, Wait } from '../ui';
import { options } from './systems';

const STEPS = () => [
  ['scope', t('Describe the scope and name an owner')],
  ['assess', t('Assess every control')],
  ['evidence', t('Attach evidence, a policy or an inherited result to every compliant control')],
  ['plan', t('Plan a task for every deficient control')],
  ['met', t('Every control is compliant or not applicable')],
] as const;

export function Readiness() {
  const { can } = useSession();
  const navigate = useNavigate();
  const q = useGet('/api/readiness');
  const users = useGet<any[]>('/api/users', {}, can('systems', 'create'));
  const [adding, setAdding] = useState(false);
  const d = q.data;
  const create = useAction((v: any) => api('POST', '/api/systems', { body: { ...v, framework_id: d.framework_id, baseline_id: d.baseline_id } }),
    (s) => navigate(`/app/systems/${s.id}`));
  if (!d) return <Wait q={q} />;
  return (
    <>
      <Heading title={t('CPCSC readiness')} sub={t('Canadian Program for Cyber Security Certification, for defence suppliers')}
        actions={can('systems', 'create') && d.framework_id && <Button onClick={() => setAdding(!adding)}>{t('Start a Level 1 checklist')}</Button>} />
      {adding && (
        <Card title={t('Start a Level 1 checklist')} className="mb-4">
          <Form submit={t('Create')} error={create.error} pending={create.isPending} onSubmit={(v) => create.mutate(v)} onCancel={() => setAdding(false)} fields={[
            { name: 'name', label: t('Name'), required: true },
            { name: 'owner_id', label: t('Owner'), type: 'select', options: options(users.data) },
            { name: 'scope', label: t('Scope'), type: 'textarea' }]} />
        </Card>
      )}
      <div className="grid gap-3 md:grid-cols-3">
        {d.levels.map((l: any) => (
          <Card key={l.level} title={t('Level {n}', { n: l.level })}>
            <p className="text-3xl font-semibold text-stone-900">{l.controls}</p>
            <p className="text-sm text-stone-500">{t('controls')}</p>
            <p className="mt-2 text-sm text-stone-700">{t(l.assessment)}</p>
            {l.note && <p className="mt-2 rounded-md bg-amber-50 p-2 text-xs text-amber-900">{t(l.note)}</p>}
          </Card>
        ))}
      </div>
      <p className="mt-3 text-sm text-stone-500">
        {t('Source: Government of Canada, retrieved {date}.', { date: d.retrieved_on })}{' '}
        <a className="underline" href={d.overview_url} target="_blank" rel="noreferrer">{t('Program overview')}</a>{' · '}
        <a className="underline" href={d.level1_url} target="_blank" rel="noreferrer">{t('Official Level 1 criteria')}</a>
      </p>
      <p className="mt-1 text-sm text-stone-500">{t('This checklist is not the official assessment criteria. Read those at the official link.')}</p>

      <div className="mt-6 grid gap-4">
        {d.systems.map((s: any) => (
          <Card key={s.id} title={s.name} actions={<Link className="text-sm text-teal-800 underline" to={`/app/systems/${s.id}`}>{t('Open controls and reports')}</Link>}>
            <p className="mb-2 text-sm text-stone-600">{t('{met} of {total} controls met', { met: s.met, total: s.total })}</p>
            <ol className="space-y-1 text-sm">
              {STEPS().map(([key, text]) => (
                <li key={key} data-done={s.steps[key]} className="flex gap-2">
                  <span aria-hidden className={s.steps[key] ? 'text-green-700' : 'text-stone-400'}>{s.steps[key] ? '✓' : '○'}</span>
                  <span>{text}</span>
                  <span className="sr-only">{s.steps[key] ? t('Done') : t('To do')}</span>
                </li>
              ))}
            </ol>
          </Card>
        ))}
        {!d.systems.length && <p className="text-sm text-stone-500">{t('No CPCSC checklist yet.')}</p>}
      </div>
      <Card title={t('Coming from CMMC?')} className="mt-6">
        <p className="text-sm text-stone-700">
          {t('Import your CMMC framework and a mapping file from an approved source, then use Move to framework to reuse assessments and evidence.')}{' '}
          <Link className="text-teal-800 underline" to="/app/frameworks">{t('Frameworks')}</Link>
        </p>
      </Card>
    </>
  );
}
