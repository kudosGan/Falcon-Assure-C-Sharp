import { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { api } from '../api/client';
import { t } from '../i18n';
import { useSession } from '../session';
import { Badge, Button, Card, DataTable, Form, Heading, label, Stat, useAction, useGet, Wait, type Field } from '../ui';
import { options } from './systems';

export function Plans() {
  const { can } = useSession();
  const q = useGet<any[]>('/api/plans');
  const users = useGet<any[]>('/api/users');
  const systems = useGet<any[]>('/api/systems');
  const [adding, setAdding] = useState(false);
  const navigate = useNavigate();
  const create = useAction((v: any) => api('POST', '/api/plans', { body: v }), (p) => navigate(`/app/plans/${p.id}`));
  return (
    <>
      <Heading title={t('Action plans')} actions={can('plans', 'create') && <Button onClick={() => setAdding(!adding)}>{t('New plan')}</Button>} />
      {adding && (
        <Card className="mb-4">
          <Form submit={t('Create')} error={create.error} onSubmit={(v) => create.mutate(v)} onCancel={() => setAdding(false)} fields={[
            { name: 'name', label: t('Name'), required: true },
            { name: 'system_id', label: t('System'), type: 'select', options: options(systems.data) },
            { name: 'owner_id', label: t('Owner'), type: 'select', options: options(users.data) },
            { name: 'description', label: t('Description'), type: 'textarea' }]} />
        </Card>
      )}
      <Wait q={q} />
      <Card>
        <DataTable rows={q.data ?? []} columns={[
          { key: 'name', title: t('Plan'), render: (p) => <Link className="font-medium text-teal-800 underline" to={`/app/plans/${p.id}`}>{p.name}</Link> },
          { key: 'owner', title: t('Owner') },
          { key: 'progress', title: t('Progress'), render: (p) => `${p.progress}%` },
          { key: 'overdue', title: t('Overdue tasks') },
          { key: 'tasks', title: t('Tasks'), value: (p) => p.tasks.length, render: (p) => p.tasks.length },
        ]} />
      </Card>
    </>
  );
}

const DAY = 86_400_000;
const ROW = 30;

/** Tasks in start order, each followed by its sub-tasks. */
function ordered(tasks: any[], parent: number | null = null, depth = 0): any[] {
  return tasks.filter((x) => x.parent_id === parent).flatMap((x) => [{ ...x, depth }, ...ordered(tasks, x.id, depth + 1)]);
}

export function Gantt({ tasks }: { tasks: any[] }) {
  if (!tasks.length) return <p className="text-sm text-stone-500">{t('Add a task to see the timeline.')}</p>;
  const rows = ordered(tasks);
  const time = (d: string) => Date.parse(d);
  const first = Math.min(...rows.map((r) => time(r.start_date)));
  const last = Math.max(...rows.map((r) => time(r.due_date))) + DAY;
  const left = 260, width = 700, height = rows.length * ROW + 24;
  const x = (ms: number) => left + ((ms - first) / (last - first)) * width;
  const at = new Map(rows.map((r, i) => [r.id, i]));
  const ticks = [0, 0.25, 0.5, 0.75, 1].map((f) => first + (last - first) * f);
  const today = Date.now();
  return (
    <div className="overflow-x-auto">
      <svg viewBox={`0 0 ${left + width + 20} ${height}`} className="min-w-[720px]" role="img" aria-label={t('Timeline of tasks, milestones and dependencies')}>
        {ticks.map((ms) => (
          <g key={ms}>
            <line x1={x(ms)} x2={x(ms)} y1={20} y2={height} stroke="#e7e5e4" />
            <text x={x(ms)} y={12} fontSize="11" textAnchor="middle" fill="#78716c">{new Date(ms).toISOString().slice(5, 10)}</text>
          </g>
        ))}
        {today > first && today < last && <line x1={x(today)} x2={x(today)} y1={20} y2={height} stroke="#d97706" strokeDasharray="4 3" />}
        {rows.map((r, i) => {
          const y = 24 + i * ROW, from = x(time(r.start_date)), to = x(time(r.due_date) + (r.is_milestone ? 0 : DAY));
          const color = r.status === 'done' ? '#115e59' : r.status === 'doing' ? '#0d9488' : '#99b8b4';
          const dep = at.get(r.depends_on);
          return (
            <g key={r.id}>
              <title>{`${r.title}: ${r.start_date} → ${r.due_date}, ${label(r.status)}`}</title>
              <text x={8 + r.depth * 16} y={y + 15} fontSize="12" fill="#292524">{r.title.length > 36 - r.depth * 2 ? `${r.title.slice(0, 34 - r.depth * 2)}…` : r.title}</text>
              {r.is_milestone
                ? <path d={`M${from} ${y + 3} l8 8 -8 8 -8 -8z`} fill="#d97706" />
                : <rect x={from} y={y + 4} width={Math.max(to - from, 4)} height={14} rx={4} fill={color} />}
              {dep !== undefined && (
                <path fill="none" stroke="#a8a29e" markerEnd="url(#arrow)"
                  d={`M${x(time(rows[dep].due_date) + (rows[dep].is_milestone ? 0 : DAY))} ${24 + dep * ROW + 11} h6 V${y + 11} H${from - (r.is_milestone ? 9 : 2)}`} />
              )}
            </g>
          );
        })}
        <defs><marker id="arrow" viewBox="0 0 8 8" refX="7" refY="4" markerWidth="6" markerHeight="6" orient="auto"><path d="M0 0L8 4L0 8z" fill="#a8a29e" /></marker></defs>
      </svg>
    </div>
  );
}

export function PlanPage() {
  const id = Number(useParams().id);
  const { can } = useSession();
  const q = useGet('/api/plans/{plan_id}', { path: { plan_id: id } });
  const users = useGet<any[]>('/api/users');
  const risks = useGet<any[]>('/api/risks', {}, can('risks'));
  const [editing, setEditing] = useState<any>(null);
  const controls = useGet<any[]>('/api/systems/{system_id}/assessments', { path: { system_id: q.data?.system_id } }, !!q.data?.system_id && can('assessments'));
  const navigate = useNavigate();
  const save = useAction((v: any) => {
    const body = { ...v, assessment_id: controls.data ? v.assessment_id : editing.assessment_id ?? null };
    return editing.id ? api('PUT', '/api/tasks/{task_id}', { path: { task_id: editing.id }, body })
      : api('POST', '/api/plans/{plan_id}/tasks', { path: { plan_id: id }, body });
  }, () => setEditing(null));
  const removeTask = useAction((task: number) => api('DELETE', '/api/tasks/{task_id}', { path: { task_id: task } }), () => setEditing(null));
  const removePlan = useAction(() => api('DELETE', '/api/plans/{plan_id}', { path: { plan_id: id } }), () => navigate('/app/plans'));
  const plan = q.data;
  if (!plan) return <Wait q={q} />;

  const others = plan.tasks.filter((x: any) => x.id !== editing?.id);
  const fields: Field[] = [
    { name: 'title', label: t('Title'), required: true, wide: true },
    { name: 'start_date', label: t('Start date'), type: 'date', required: true },
    { name: 'due_date', label: t('Due date'), type: 'date', required: true },
    { name: 'assignee_id', label: t('Assignee'), type: 'select', options: options(users.data) },
    { name: 'status', label: t('Status'), type: 'select', required: true, options: ['todo', 'doing', 'done'].map((s) => ({ value: s, label: label(s) })) },
    { name: 'parent_id', label: t('Sub-task of'), type: 'select', options: options(others, 'title') },
    { name: 'depends_on', label: t('Starts after'), type: 'select', options: options(others, 'title') },
    ...(controls.data ? [{ name: 'assessment_id', label: t('Linked control'), type: 'select', options: controls.data.map((c) => ({ value: c.id, label: `${c.control_id} ${c.title}` })) } as Field] : []),
    { name: 'risk_id', label: t('Linked risk'), type: 'select', options: options(risks.data, 'title') },
    { name: 'resources', label: t('Resources') },
    { name: 'is_milestone', label: t('Milestone'), type: 'checkbox' },
  ];
  const today = new Date().toISOString().slice(0, 10);
  return (
    <>
      <p className="mb-2 text-sm"><Link className="text-teal-800 underline" to="/app/plans">← {t('Action plans')}</Link></p>
      <Heading title={plan.name} sub={plan.description} actions={<>
        {can('plans', 'edit') && <Button onClick={() => setEditing({ status: 'todo', start_date: today, due_date: today })}>{t('New task')}</Button>}
        {can('plans', 'delete') && <Button kind="danger" onClick={() => confirm(t('Delete this plan and its tasks?')) && removePlan.mutate()}>{t('Delete plan')}</Button>}
      </>} />
      <div className="grid gap-3 sm:grid-cols-4">
        <Stat name={t('Progress')} value={`${plan.progress}%`} />
        <Stat name={t('Tasks')} value={plan.tasks.length} />
        <Stat name={t('Overdue tasks')} value={plan.overdue} />
        <Stat name={t('Owner')} value={<span className="text-base">{plan.owner || '—'}</span>} />
      </div>
      {editing && (
        <Card title={editing.id ? t('Edit task') : t('New task')} className="mt-4">
          <Form key={editing.id ?? 'new'} initial={editing} fields={fields} submit={t('Save')} error={save.error} pending={save.isPending} onSubmit={(v) => save.mutate(v)} onCancel={() => setEditing(null)} />
          {editing.id && can('plans', 'delete') && <Button kind="danger" className="mt-3" onClick={() => removeTask.mutate(editing.id)}>{t('Delete task')}</Button>}
        </Card>
      )}
      <Card title={t('Timeline')} className="mt-4"><Gantt tasks={plan.tasks} /></Card>
      <Card title={t('Tasks')} className="mt-4">
        <DataTable rows={plan.tasks as any[]} columns={[
          { key: 'title', title: t('Task'), render: (x) => can('plans', 'edit') ? <button type="button" className="text-left font-medium text-teal-800 underline" onClick={() => setEditing(x)}>{x.title}</button> : x.title },
          { key: 'assignee', title: t('Assignee') },
          { key: 'start_date', title: t('Start date') },
          { key: 'due_date', title: t('Due date') },
          { key: 'status', title: t('Status'), render: (x) => <Badge value={x.status} /> },
          { key: 'resources', title: t('Resources') },
        ]} />
      </Card>
    </>
  );
}
