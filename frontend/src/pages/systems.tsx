import { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { api, url } from '../api/client';
import { Trend } from '../charts';
import { t } from '../i18n';
import { useSession } from '../session';
import { Badge, Button, Card, DataTable, ErrorNote, Form, Heading, inputClass, label, Stat, STATUS_COLORS, useAction, useGet, Wait, type Field } from '../ui';
import { DraftCard } from './assistant';

export const download = 'rounded-md border border-stone-300 bg-white px-3 py-1.5 text-sm font-medium text-stone-700 hover:bg-stone-100';

export const options = (items: any[] = [], name = 'name') => items.map((i) => ({ value: i.id as number, label: i[name] as string }));

export function Dashboard() {
  const { can } = useSession();
  const q = useGet('/api/dashboard');
  const d = q.data;
  if (!d) return <Wait q={q} />;
  return (
    <>
      <Heading title={t('Dashboard')} sub={t('Compliance posture now and over time')}
        actions={can('reports') && <a className={download} href={url('/api/dashboard.pdf')}>{t('Export PDF')}</a>} />
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <Stat name={t('Compliant share of applicable controls')} value={`${d.posture}%`} />
        {['compliant', 'deficient', 'incomplete'].map((s) => <Stat key={s} name={label(s)} value={d.totals[s]} color={STATUS_COLORS[s]} />)}
      </div>
      <Card title={t('Control status, last 90 days')} className="mt-4">
        <Trend data={d.trend} series={['compliant', 'deficient', 'incomplete'].map((s) => ({ key: s, color: STATUS_COLORS[s] }))} />
      </Card>
      <Card title={t('Systems')} className="mt-4"><SystemTable rows={d.systems} /></Card>
    </>
  );
}

const SystemTable = ({ rows }: { rows: any[] }) => (
  <DataTable rows={rows} columns={[
    { key: 'name', title: t('System'), render: (s) => <Link className="font-medium text-teal-800 underline" to={`/app/systems/${s.id}`}>{s.name}</Link> },
    { key: 'framework', title: t('Framework') },
    { key: 'profile', title: t('Profile') },
    { key: 'owner', title: t('Owner') },
    { key: 'stage', title: t('Stage'), render: (s) => <Badge value={s.stage} /> },
    ...['compliant', 'deficient', 'incomplete'].map((k) => ({ key: k, title: label(k), value: (s: any) => s.counts[k], render: (s: any) => s.counts[k] })),
  ]} />
);

export function useSystemFields(framework: number | string | undefined): Field[] {
  const frameworks = useGet<any[]>('/api/frameworks');
  const users = useGet<any[]>('/api/users');
  const chosen = frameworks.data?.find((f) => f.id === Number(framework));
  return [
    { name: 'name', label: t('Name'), required: true },
    { name: 'owner_id', label: t('Owner'), type: 'select', options: options(users.data) },
    { name: 'baseline_id', label: t('Baseline or profile'), type: 'select', options: options(chosen?.baselines) },
    { name: 'attributes', label: t('Attributes (comma separated)') },
    { name: 'description', label: t('Description'), type: 'textarea' },
    { name: 'scope', label: t('Scope'), type: 'textarea' },
    { name: 'is_common_service', label: t('Shared service other systems can inherit from'), type: 'checkbox', wide: true },
  ];
}

export const splitTags = (v: unknown) => String(v ?? '').split(',').map((x) => x.trim()).filter(Boolean);

export function Systems() {
  const { can } = useSession();
  const q = useGet<any[]>('/api/systems');
  const frameworks = useGet<any[]>('/api/frameworks');
  const [adding, setAdding] = useState(false);
  const [framework, setFramework] = useState<string>('');
  const fields = useSystemFields(framework);
  const navigate = useNavigate();
  const create = useAction((v: any) => api('POST', '/api/systems', { body: { ...v, attributes: splitTags(v.attributes), framework_id: Number(framework) } }),
    (s) => navigate(`/app/systems/${s.id}`));
  return (
    <>
      <Heading title={t('Systems and projects')} actions={can('systems', 'create') && <Button onClick={() => setAdding(!adding)}>{t('New system')}</Button>} />
      {adding && (
        <Card title={t('New system')} className="mb-4">
          <label className="mb-3 block text-sm font-medium text-stone-600">{t('Framework')} *
            <select className={inputClass} value={framework} onChange={(e) => setFramework(e.target.value)}>
              <option value="">—</option>
              {frameworks.data?.map((f) => <option key={f.id} value={f.id}>{f.name} {f.version}</option>)}
            </select>
          </label>
          {framework ? <Form key={framework} fields={fields} submit={t('Create')} pending={create.isPending} error={create.error} onSubmit={(v) => create.mutate(v)} onCancel={() => setAdding(false)} />
            : <p className="text-sm text-stone-500">{t('Choose a framework first.')}</p>}
        </Card>
      )}
      <Wait q={q} />
      {q.data && <Card><SystemTable rows={q.data} /></Card>}
    </>
  );
}

export function SystemPage() {
  const id = Number(useParams().id);
  const { can } = useSession();
  const navigate = useNavigate();
  const system = useGet('/api/systems/{system_id}', { path: { system_id: id } });
  const controls = useGet<any[]>('/api/systems/{system_id}/assessments', { path: { system_id: id } }, can('assessments'));
  const flow = useGet('/api/systems/{system_id}/workflow', { path: { system_id: id } });
  const all = useGet<any[]>('/api/systems');
  const frameworks = useGet<any[]>('/api/frameworks');
  const [status, setStatus] = useState('');
  const [panel, setPanel] = useState<'' | 'edit' | 'controls' | 'migrate'>('');
  const [draft, setDraft] = useState<any>(null);
  const [migrated, setMigrated] = useState<any>(null);
  const s = system.data;
  const fields = useSystemFields(s?.framework_id);
  const path = { system_id: id };

  const advance = useAction(() => api('POST', '/api/systems/{system_id}/advance', { path }));
  const reopen = useAction(() => api('POST', '/api/systems/{system_id}/reopen', { path }));
  const save = useAction((v: any) => api('PATCH', '/api/systems/{system_id}', { path, body: { ...v, baseline_id: undefined, attributes: splitTags(v.attributes) } }), () => setPanel(''));
  const select = useAction((v: any) => api('POST', '/api/systems/{system_id}/controls', { path, body: { baseline_id: v.baseline_id, control_ids: splitTags(v.control_ids) } }), () => setPanel(''));
  const inherit = useAction((service: number) => api('POST', '/api/systems/{system_id}/inherit', { path, body: { service_id: service } }));
  const migrate = useAction((v: any) => api('POST', '/api/systems/{system_id}/migrate', { path, body: v }), (r) => { setMigrated(r); setPanel(''); });
  const remove = useAction(() => api('DELETE', '/api/systems/{system_id}', { path }), () => navigate('/app/systems'));
  const ask = useAction((what: '/api/ai/gap-analysis' | '/api/ai/suggest-risks') => api('POST', what, { body: { system_id: id } }), setDraft);

  if (!s) return <Wait q={system} />;
  const services = all.data?.filter((x) => x.is_common_service && x.id !== id) ?? [];
  const framework = frameworks.data?.find((f) => f.id === s.framework_id);
  return (
    <>
      <Heading title={s.name} sub={`${s.framework} · ${t('Profile')}: ${s.profile} · ${t('Owner')}: ${s.owner || '—'}${s.is_common_service ? ` · ${t('Shared service')}` : ''}`}
        actions={<>
          {can('reports') && <>
            <a className={download} href={url('/api/systems/{system_id}/report.pdf', { path })}>{t('Assessment report')}</a>
            <a className={download} href={url('/api/systems/{system_id}/ssp.pdf', { path })}>{t('Security plan (SSP)')}</a>
            <a className={download} href={url('/api/systems/{system_id}/poam.csv', { path })}>{t('Plan of action (CSV)')}</a>
          </>}
          {can('systems', 'edit') && <Button kind="ghost" onClick={() => setPanel(panel === 'edit' ? '' : 'edit')}>{t('Edit')}</Button>}
        </>} />
      <p className="mb-2 max-w-3xl text-stone-700">{s.description}</p>
      <div className="mb-4 flex flex-wrap gap-1.5">{s.attributes.map((a: string) => <span key={a} className="rounded bg-teal-50 px-2 py-0.5 text-xs text-teal-900">{a}</span>)}</div>

      <div className="grid gap-3 sm:grid-cols-3">
        {['compliant', 'deficient', 'incomplete'].map((k) => <Stat key={k} name={label(k)} value={s.counts[k]} color={STATUS_COLORS[k]} />)}
      </div>

      <Card title={t('Authorization workflow')} className="mt-4">
        <ol className="flex flex-wrap gap-2">
          {flow.data?.stages.map((stage: string, i: number) => (
            <li key={stage} aria-current={stage === s.stage ? 'step' : undefined}
              className={`rounded-full px-3 py-1 text-sm ${stage === s.stage ? 'bg-teal-800 font-semibold text-white' : i < flow.data.stages.indexOf(s.stage) ? 'bg-teal-100 text-teal-900' : 'bg-stone-100 text-stone-500'}`}>
              {label(stage)}
            </li>
          ))}
        </ol>
        {flow.data?.blockers.length > 0 && <p className="mt-2 text-sm text-amber-800">{t('Before the next stage:')} {flow.data.blockers.join(' · ')}</p>}
        <ErrorNote error={advance.error} />
        {can('systems', 'edit') && (
          <div className="mt-3 flex gap-2">
            {s.stage !== 'authorized' && <Button disabled={!flow.data || flow.data.blockers.length > 0 || advance.isPending} onClick={() => advance.mutate()}>{t('Move to next stage')}</Button>}
            {s.stage === 'authorized' && <Button kind="ghost" onClick={() => reopen.mutate()}>{t('Reopen assessment')}</Button>}
          </div>
        )}
      </Card>

      {panel === 'edit' && (
        <Card title={t('Edit')} className="mt-4">
          <Form fields={fields.filter((f) => f.name !== 'baseline_id')} initial={{ ...s, attributes: s.attributes.join(', ') }}
            submit={t('Save')} error={save.error} pending={save.isPending} onSubmit={(v) => save.mutate(v)} onCancel={() => setPanel('')} />
          {can('systems', 'delete') && <Button kind="danger" className="mt-3" onClick={() => confirm(t('Delete this system and its assessments?')) && remove.mutate()}>{t('Delete system')}</Button>}
          <ErrorNote error={remove.error} />
        </Card>
      )}

      <Card title={t('Controls')} className="mt-4" actions={<>
        <select aria-label={t('Status')} className={`${inputClass} w-44`} value={status} onChange={(e) => setStatus(e.target.value)}>
          <option value="">{t('All statuses')}</option>
          {['compliant', 'deficient', 'incomplete', 'not_applicable'].map((v) => <option key={v} value={v}>{label(v)}</option>)}
        </select>
        {can('systems', 'edit') && <Button kind="ghost" onClick={() => setPanel(panel === 'controls' ? '' : 'controls')}>{t('Select controls')}</Button>}
        {can('systems', 'create') && <Button kind="ghost" onClick={() => setPanel(panel === 'migrate' ? '' : 'migrate')}>{t('Move to framework')}</Button>}
        {can('ai', 'create') && can('plans', 'create') && <Button kind="ghost" disabled={ask.isPending} onClick={() => ask.mutate('/api/ai/gap-analysis')}>{t('AI gap analysis')}</Button>}
        {can('ai', 'create') && can('risks', 'create') && <Button kind="ghost" disabled={ask.isPending} onClick={() => ask.mutate('/api/ai/suggest-risks')}>{t('AI risk suggestions')}</Button>}
      </>}>
        {panel === 'controls' && (
          <div className="mb-4 rounded-lg bg-stone-50 p-3">
            <Form submit={t('Add controls')} error={select.error} onSubmit={(v) => select.mutate(v)} onCancel={() => setPanel('')} fields={[
              { name: 'baseline_id', label: t('Baseline or profile'), type: 'select', options: options(framework?.baselines) },
              { name: 'control_ids', label: t('Or control IDs (comma separated)') }]} />
          </div>
        )}
        {panel === 'migrate' && (
          <div className="mb-4 rounded-lg bg-stone-50 p-3">
            <p className="mb-2 text-sm text-stone-600">{t('Creates a new system and carries assessments and evidence across your imported mappings.')}</p>
            <Form submit={t('Move')} error={migrate.error} pending={migrate.isPending} onSubmit={(v) => migrate.mutate(v)} onCancel={() => setPanel('')}
              initial={{ name: `${s.name} (${t('new framework')})` }} fields={[
                { name: 'name', label: t('Name of the new system'), required: true },
                { name: 'framework_id', label: t('Target framework'), type: 'select', required: true,
                  options: frameworks.data?.filter((f) => f.id !== s.framework_id).map((f) => ({ value: f.id, label: `${f.name} ${f.version}` })) }]} />
          </div>
        )}
        {migrated && (
          <div className="mb-4 rounded-lg bg-teal-50 p-3 text-sm">
            <p>{t('{mapped} controls mapped, {evidence} evidence files carried over, {gaps} gaps.', { mapped: migrated.mapped, evidence: migrated.evidence_carried, gaps: migrated.gaps.length })} <Link className="underline" to={`/app/systems/${migrated.system_id}`} onClick={() => setMigrated(null)}>{t('Open the new system')}</Link></p>
            <details><summary>{t('Gaps')}</summary><ul className="list-disc pl-5">{migrated.gaps.map((g: any) => <li key={g.control_id}>{g.control_id} {g.title}</li>)}</ul></details>
          </div>
        )}
        <ErrorNote error={ask.error} />
        {draft && <DraftCard draft={draft} onDone={() => setDraft(null)} />}
        {services.length > 0 && can('systems', 'edit') && !s.is_common_service && (
          <p className="mb-3 flex flex-wrap items-center gap-2 text-sm text-stone-600">{t('Inherit controls from:')}
            {services.map((x) => <Button key={x.id} kind="ghost" onClick={() => inherit.mutate(x.id)}>{x.name}</Button>)}
            {inherit.data && <span>{t('{n} controls inherited', { n: inherit.data.inherited })}</span>}
          </p>
        )}
        <DataTable rows={(controls.data ?? []).filter((c) => !status || c.status === status)} empty={t('No controls selected yet.')} columns={[
          { key: 'control_id', title: t('ID'), render: (c) => <Link className="font-medium text-teal-800 underline" to={`/app/assessments/${c.id}`}>{c.control_id}</Link> },
          { key: 'title', title: t('Control') },
          { key: 'status', title: t('Status'), render: (c) => <Badge value={c.status} /> },
          { key: 'maturity', title: t('Maturity'), render: (c) => `${c.maturity ?? '—'} / ${c.target_maturity}` },
          { key: 'priority', title: t('Priority'), value: (c) => (c.priority ? t('Yes') : ''), render: (c) => (c.priority ? '★' : '') },
          { key: 'owner', title: t('Owner') },
          { key: 'review_state', title: t('Review'), render: (c) => <Badge value={c.review_state} /> },
          { key: 'inherited_from_name', title: t('Inherited from') },
          { key: 'evidence_count', title: t('Evidence') },
        ]} />
      </Card>
    </>
  );
}

export { Trend };
