import { useState } from 'react';
import { api } from '../api/client';
import { HeatMap, Levels, Trend } from '../charts';
import { t } from '../i18n';
import { useSession } from '../session';
import { Badge, Button, Card, DataTable, Form, Heading, label, Stat, STATUS_COLORS, useAction, useGet, Wait, type Field } from '../ui';
import { options } from './systems';

const BLANK = { likelihood: 3, impact: 3, residual_likelihood: 3, residual_impact: 3, status: 'unaddressed' };

export function Risks() {
  const { can } = useSession();
  const board = useGet('/api/risk-dashboard');
  const risks = useGet<any[]>('/api/risks');
  const systems = useGet<any[]>('/api/systems');
  const users = useGet<any[]>('/api/users');
  const [editing, setEditing] = useState<any>(null);
  const save = useAction((v: any) => {
    const body = { ...v, assessment_id: editing.assessment_id ?? null };
    return editing.id ? api('PUT', '/api/risks/{risk_id}', { path: { risk_id: editing.id }, body }) : api('POST', '/api/risks', { body });
  }, () => setEditing(null));
  const remove = useAction((id: number) => api('DELETE', '/api/risks/{risk_id}', { path: { risk_id: id } }), () => setEditing(null));
  const d = board.data;
  if (!d) return <Wait q={board} />;

  const scale = (names: string[]) => names.map((n, i) => ({ value: i + 1, label: `${i + 1} – ${t(n)}` }));
  const fields: Field[] = [
    { name: 'title', label: t('Title'), required: true, wide: true },
    { name: 'system_id', label: t('System'), type: 'select', options: options(systems.data) },
    { name: 'owner_id', label: t('Owner'), type: 'select', options: options(users.data) },
    { name: 'likelihood', label: t('Inherent likelihood'), type: 'select', required: true, options: scale(d.likelihood) },
    { name: 'impact', label: t('Inherent impact'), type: 'select', required: true, options: scale(d.impact) },
    { name: 'residual_likelihood', label: t('Residual likelihood'), type: 'select', required: true, options: scale(d.likelihood) },
    { name: 'residual_impact', label: t('Residual impact'), type: 'select', required: true, options: scale(d.impact) },
    { name: 'status', label: t('Status'), type: 'select', required: true, options: ['unaddressed', 'accepted', 'avoided', 'mitigated'].map((s) => ({ value: s, label: label(s) })) },
    { name: 'description', label: t('Description'), type: 'textarea' },
    { name: 'treatment', label: t('Treatment'), type: 'textarea' },
  ];

  return (
    <>
      <Heading title={t('Risk')} sub={t('Residual score of risks that are not avoided. The maximum is 25 for each risk.')}
        actions={can('risks', 'create') && <Button onClick={() => setEditing(BLANK)}>{t('New risk')}</Button>} />
      {editing && (
        <Card title={editing.id ? t('Edit risk') : t('New risk')} className="mb-4">
          <Form key={editing.id ?? 'new'} initial={editing} fields={fields} submit={t('Save')} error={save.error} pending={save.isPending} onSubmit={(v) => save.mutate(v)} onCancel={() => setEditing(null)} />
          {editing.id && can('risks', 'delete') && <Button kind="danger" className="mt-3" onClick={() => confirm(t('Delete this risk?')) && remove.mutate(editing.id)}>{t('Delete')}</Button>}
        </Card>
      )}
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
        <Stat name={t('Cumulative score')} value={<>{d.score}<span className="text-base text-stone-500"> / {d.max_score}</span></>} />
        {Object.entries(d.by_status).map(([s, n]) => <Stat key={s} name={label(s)} value={n as number} />)}
      </div>
      <div className="mt-4 grid gap-4 lg:grid-cols-2">
        <Card title={t('Heat map (residual)')}><HeatMap matrix={d.matrix} likelihood={d.likelihood} impact={d.impact} /></Card>
        <Card title={t('Risks by level')}><Levels counts={d.by_level} /></Card>
        <Card title={t('Score, last 30 days')}><Trend data={d.trend} series={[{ key: 'score', name: t('Score'), color: '#0f766e' }]} /></Card>
        <Card title={t('Count by level, last 30 days')}>
          <Trend data={d.trend} series={['Low', 'Medium', 'High', 'Critical'].map((k) => ({ key: k, name: t(k), color: STATUS_COLORS[k] }))} />
        </Card>
      </div>
      <Card title={t('Top 5 risks')} className="mt-4">
        <ol className="list-decimal pl-5 text-sm">{d.top.map((r: any) => <li key={r.id} className="py-0.5">{r.title} — {t(r.level)} ({r.residual_score})</li>)}</ol>
      </Card>
      <Card title={t('Risk register')} className="mt-4">
        <DataTable rows={risks.data ?? []} columns={[
          { key: 'title', title: t('Risk'), render: (r) => can('risks', 'edit') ? <button type="button" className="text-left font-medium text-teal-800 underline" onClick={() => { setEditing(r); window.scrollTo(0, 0); }}>{r.title}</button> : r.title },
          { key: 'system', title: t('System') },
          { key: 'inherent_score', title: t('Inherent') },
          { key: 'residual_score', title: t('Residual') },
          { key: 'level', title: t('Level'), render: (r) => <Badge value={r.level} /> },
          { key: 'status', title: t('Status'), render: (r) => label(r.status) },
          { key: 'owner', title: t('Owner') },
        ]} />
      </Card>
      <Card title={t('Systems with deficient or unassessed controls')} className="mt-4">
        <DataTable rows={d.weak_systems} columns={[
          { key: 'name', title: t('System'), render: (s) => <a className="text-teal-800 underline" href={`/app/systems/${s.id}`}>{s.name}</a> },
          { key: 'deficient', title: label('deficient') },
          { key: 'incomplete', title: label('incomplete') },
        ]} />
      </Card>
    </>
  );
}
