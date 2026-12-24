import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { api } from '../api/client';
import { getLanguage, setLanguage, t, type Language } from '../i18n';
import { useSession } from '../session';
import { Badge, Button, Card, DataTable, ErrorNote, Form, Heading, inputClass, Stat, Tabs, useAction, useGet, Wait } from '../ui';
import { options, splitTags } from './systems';

export function Users() {
  const { can } = useSession();
  const users = useGet<any[]>('/api/users');
  const roles = useGet<any[]>('/api/roles');
  const [adding, setAdding] = useState(false);
  const create = useAction((v: any) => api('POST', '/api/users', { body: { ...v, attributes: splitTags(v.attributes) } }), () => setAdding(false));
  return (
    <>
      <Heading title={t('Users')} actions={can('users', 'create') && <Button onClick={() => setAdding(!adding)}>{t('New user')}</Button>} />
      {adding && (
        <Card className="mb-4">
          <Form submit={t('Create')} error={create.error} onSubmit={(v) => create.mutate(v)} onCancel={() => setAdding(false)} fields={[
            { name: 'name', label: t('Name'), required: true }, { name: 'email', label: t('Email'), type: 'email', required: true },
            { name: 'role_id', label: t('Role'), type: 'select', required: true, options: options(roles.data) },
            { name: 'password', label: t('Password (12 characters or more)'), type: 'password', required: true },
            { name: 'attributes', label: t('Attributes (comma separated)'), wide: true }]} />
        </Card>
      )}
      <Wait q={users} />
      <Card>
        <DataTable rows={users.data ?? []} columns={[
          { key: 'name', title: t('Name'), render: (u) => <Link className="font-medium text-teal-800 underline" to={`/app/users/${u.id}`}>{u.name}</Link> },
          { key: 'email', title: t('Email') }, { key: 'role', title: t('Role') },
          { key: 'locked', title: t('Locked'), value: (u) => (u.locked ? t('Yes') : ''), render: (u) => (u.locked ? t('Yes') : '') },
          { key: 'active', title: t('Active'), value: (u) => (u.active ? t('Yes') : t('No')), render: (u) => (u.active ? t('Yes') : t('No')) },
        ]} />
      </Card>
    </>
  );
}

export function UserPage() {
  const id = Number(useParams().id);
  const { can, me } = useSession();
  const q = useGet('/api/users/{user_id}', { path: { user_id: id } });
  const roles = useGet<any[]>('/api/roles');
  const edit = useAction((body: any) => api('PATCH', '/api/users/{user_id}', { path: { user_id: id }, body }));
  const u = q.data;
  if (!u) return <Wait q={q} />;
  return (
    <>
      <Heading title={u.name} sub={`${u.email} · ${u.role}`} actions={can('users', 'edit') && <>
        {u.locked && <Button onClick={() => edit.mutate({ unlock: true })}>{t('Unlock')}</Button>}
        <Button kind="ghost" onClick={() => edit.mutate({ must_reset: true })}>{t('Require password reset')}</Button>
        {u.id !== me.id && <Button kind="danger" onClick={() => edit.mutate({ active: !u.active })}>{u.active ? t('Disable') : t('Enable')}</Button>}
      </>} />
      <ErrorNote error={edit.error} />
      <p className="mb-3 text-sm">{t('Account status')}: <b>{[u.active ? t('Active') : t('Disabled'), u.locked && t('Locked'), u.must_reset && t('Must reset password'), u.mfa_enabled ? t('MFA on') : t('MFA off')].filter(Boolean).join(' · ')}</b></p>
      <div className="mb-4 grid gap-3 sm:grid-cols-3">
        <Stat name={t('Tasks')} value={u.counts.tasks} /><Stat name={t('Roles')} value={u.counts.roles} /><Stat name={t('Attributes')} value={u.counts.attributes} />
      </div>
      <Tabs tabs={[
        { name: t('Task list'), content: () => (
          <Card><DataTable rows={u.tasks as any[]} columns={[
            { key: 'title', title: t('Task'), render: (x) => <Link className="underline" to={`/app/plans/${x.plan_id}`}>{x.title}</Link> },
            { key: 'due_date', title: t('Due date') }, { key: 'status', title: t('Status'), render: (x) => <Badge value={x.status} /> }]} /></Card>) },
        { name: t('Recent activity'), content: () => (
          <Card><DataTable rows={u.activity as any[]} columns={[
            { key: 'at', title: t('When'), render: (x) => x.at.slice(0, 16).replace('T', ' ') },
            { key: 'action', title: t('Action') }, { key: 'entity_type', title: t('Record') }]} /></Card>) },
        { name: t('Access control'), content: () => (
          <Card>
            {can('users', 'edit') && (
              <Form key={`${u.role_id}-${u.attributes}`} initial={{ role_id: u.role_id, attributes: u.attributes.join(', ') }} submit={t('Save')}
                onSubmit={(v) => edit.mutate({ role_id: v.role_id, attributes: splitTags(v.attributes) })} fields={[
                  { name: 'role_id', label: t('Role'), type: 'select', required: true, options: options(roles.data) },
                  { name: 'attributes', label: t('Attributes (comma separated)') }]} />
            )}
            <ul className="mt-3 text-sm">{Object.entries(u.permissions as Record<string, string[]>).map(([f, a]) => <li key={f}><b>{t(f)}</b>: {a.map((x) => t(x)).join(', ')}</li>)}</ul>
          </Card>) },
      ]} />
    </>
  );
}

const ACTIONS = ['read', 'create', 'edit', 'delete'];
const FEATURES = ['frameworks', 'systems', 'assessments', 'evidence', 'policies', 'risks', 'plans', 'reports', 'ai', 'users', 'settings', 'audit'];

function Roles() {
  const { can } = useSession();
  const roles = useGet<any[]>('/api/roles');
  const [name, setName] = useState('');
  const [perms, setPerms] = useState<Record<string, string[]>>({});
  const [editing, setEditing] = useState<any>(null);
  const clear = () => { setEditing(null); setName(''); setPerms({}); };
  const create = useAction(() => editing
    ? api('PUT', '/api/roles/{role_id}', { path: { role_id: editing.id }, body: { name, permissions: perms, requires_mfa: editing.requires_mfa } })
    : api('POST', '/api/roles', { body: { name, permissions: perms, requires_mfa: false } }), clear);
  const mfa = useAction((r: any) => api('PUT', '/api/roles/{role_id}', { path: { role_id: r.id }, body: { name: r.name, permissions: r.permissions, requires_mfa: !r.requires_mfa } }));
  const toggle = (f: string, a: string) => setPerms((p) => ({ ...p, [f]: p[f]?.includes(a) ? p[f].filter((x) => x !== a) : [...(p[f] ?? []), a] }));
  return (
    <Card title={t('Roles')}>
      <ul className="mb-4 text-sm">
        {roles.data?.map((r) => (
          <li key={r.id} className="flex items-center gap-3 py-1">
            <span className="w-48 font-medium">{r.name}</span>
            <label className="flex items-center gap-1"><input type="checkbox" checked={r.requires_mfa} disabled={!can('users', 'edit')} onChange={() => mfa.mutate(r)} />{t('Requires MFA')}</label>
            {!r.is_system && can('users', 'edit') && <Button kind="ghost" onClick={() => { setEditing(r); setName(r.name); setPerms(r.permissions); }}>{t('Edit')}</Button>}
          </li>
        ))}
      </ul>
      {can('users', 'create') && (
        <div className="text-sm">
          <input className={`${inputClass} mb-2 max-w-xs`} placeholder={t('New custom role name')} value={name} onChange={(e) => setName(e.target.value)} />
          <table><thead><tr><th />{ACTIONS.map((a) => <th key={a} className="px-2 font-medium">{t(a)}</th>)}</tr></thead>
            <tbody>{FEATURES.map((f) => <tr key={f}><td className="pr-3">{t(f)}</td>{ACTIONS.map((a) => <td key={a} className="text-center"><input type="checkbox" aria-label={`${t(f)} ${t(a)}`} checked={perms[f]?.includes(a) ?? false} onChange={() => toggle(f, a)} /></td>)}</tr>)}</tbody></table>
          <ErrorNote error={create.error} />
          <div className="mt-2 flex gap-2">
            <Button disabled={!name} onClick={() => create.mutate()}>{editing ? t('Save') : t('Create role')}</Button>
            {editing && <Button kind="ghost" onClick={clear}>{t('Cancel')}</Button>}
          </div>
        </div>
      )}
    </Card>
  );
}

function Account() {
  const { me } = useSession();
  const setup = useAction(() => api('POST', '/api/auth/mfa/setup'));
  const enable = useAction((v: any) => api('POST', '/api/auth/mfa/enable', { body: v }));
  const profile = useAction((v: any) => api('PATCH', '/api/me', { body: v }));
  return (
    <div className="grid gap-4">
      <Card title={t('Language')}>
        <select className={`${inputClass} max-w-xs`} value={getLanguage()} onChange={async (e) => { await profile.mutateAsync({ language: e.target.value }); setLanguage(e.target.value as Language); }}>
          <option value="en">English</option><option value="fr">Français</option>
        </select>
      </Card>
      <Card title={t('Multi-factor authentication')}>
        {me.mfa_enabled ? <p className="text-sm">{t('MFA is on for your account.')}</p> : (
          <>
            {!setup.data && <Button onClick={() => setup.mutate()}>{t('Set up MFA')}</Button>}
            {setup.data && (
              <>
                <p className="mb-2 text-sm">{t('Add this key to your authenticator app, then enter the code it shows.')}<br /><code className="select-all break-all">{setup.data.secret}</code></p>
                <Form submit={t('Turn on')} error={enable.error} onSubmit={(v) => enable.mutate(v)} fields={[{ name: 'code', label: t('6-digit code'), required: true }]} />
              </>
            )}
          </>
        )}
      </Card>
      <Card title={t('Change password')}>
        <Form key={String(profile.isSuccess)} submit={t('Change password')} error={profile.error} onSubmit={(v) => profile.mutate(v)} fields={[
          { name: 'current_password', label: t('Current password'), type: 'password', required: true },
          { name: 'new_password', label: t('New password (12 characters or more)'), type: 'password', required: true }]} />
      </Card>
    </div>
  );
}

function Organization() {
  const { can } = useSession();
  const org = useGet('/api/organization');
  const billing = useGet('/api/billing');
  const save = useAction((body: any) => api('PATCH', '/api/organization', { body }));
  const checkout = useAction(() => api('POST', '/api/billing/checkout'), (r) => { location.href = r.url; });
  const o = org.data;
  if (!o) return <Wait q={org} />;
  return (
    <div className="grid gap-4">
      <Card title={t('Organization, AI and workflow')}>
        {!can('settings', 'edit') && <p className="mb-3 text-sm text-stone-500">{t('You can view these settings but not change them.')}</p>}
        <fieldset disabled={!can('settings', 'edit')}>
        <Form key={JSON.stringify(o)} initial={{ ...o, ...o.workflow }} submit={t('Save')} error={save.error}
          onSubmit={(v) => save.mutate({ name: v.name, ai_enabled: v.ai_enabled, ai_provider: v.ai_provider, ai_token_limit: v.ai_token_limit,
            workflow: { require_all_assessed: v.require_all_assessed, require_all_approved: v.require_all_approved, separation_of_duties: v.separation_of_duties } })}
          fields={[
            { name: 'name', label: t('Organization name'), required: true },
            { name: 'ai_provider', label: t('AI provider'), type: 'select', required: true, options: [{ value: 'claude', label: 'Claude API (Anthropic)' }, { value: 'ollama', label: t('Ollama (this machine)') }, { value: 'mock', label: t('Mock (no model)') }] },
            { name: 'ai_token_limit', label: t('Monthly AI token limit'), type: 'number', min: 0 },
            { name: 'ai_enabled', label: t('AI features enabled'), type: 'checkbox' },
            { name: 'require_all_assessed', label: t('Review needs every control assessed'), type: 'checkbox', wide: true },
            { name: 'require_all_approved', label: t('Authorization needs every control approved'), type: 'checkbox', wide: true },
            { name: 'separation_of_duties', label: t('Owners cannot approve their own controls'), type: 'checkbox', wide: true }]} />
        </fieldset>
      </Card>
      <Card title={t('Plan and billing')}>
        <p className="text-sm">{t('Current plan')}: <b>{billing.data?.plan}</b></p>
        {billing.data?.checkout_available ? <Button onClick={() => checkout.mutate()}>{t('Upgrade (test mode)')}</Button>
          : <p className="text-sm text-stone-500">{t('Billing is not configured in this installation.')}</p>}
        <ErrorNote error={checkout.error} />
      </Card>
    </div>
  );
}

function Audit() {
  const q = useGet<any[]>('/api/audit', { query: { limit: 500 } });
  return (
    <Card title={t('Audit log (append-only)')}>
      <DataTable rows={q.data ?? []} columns={[
        { key: 'at', title: t('When'), render: (x) => x.at.slice(0, 19).replace('T', ' ') },
        { key: 'actor', title: t('Who') }, { key: 'action', title: t('Action') }, { key: 'entity_type', title: t('Record') }, { key: 'entity_id', title: 'ID' },
        { key: 'change', title: t('Change'), value: (x) => JSON.stringify(x.after), render: (x) => (x.before || x.after) &&
          <details><summary className="cursor-pointer">{t('View')}</summary><pre className="max-w-md overflow-auto text-xs">{JSON.stringify({ before: x.before, after: x.after }, null, 1)}</pre></details> },
      ]} />
    </Card>
  );
}

export function Settings() {
  const { can } = useSession();
  return (
    <>
      <Heading title={t('Settings')} />
      <Tabs tabs={[
        { name: t('My account'), content: () => <Account /> },
        ...(can('settings') ? [{ name: t('Organization'), content: () => <Organization /> }] : []),
        ...(can('users') ? [{ name: t('Roles'), content: () => <Roles /> }] : []),
        ...(can('audit') ? [{ name: t('Audit log'), content: () => <Audit /> }] : []),
      ]} />
    </>
  );
}

export function Platform() {
  const q = useGet<any[]>('/api/platform/organizations');
  const set = useAction((o: any) => api('PATCH', '/api/platform/organizations/{org_id}', { path: { org_id: o.id }, body: { status: o.status === 'active' ? 'suspended' : 'active' } }));
  return (
    <>
      <Heading title={t('Platform administration')} sub={t('Organization accounts only. Compliance data is not visible here.')} />
      <Card>
        <DataTable rows={q.data ?? []} columns={[
          { key: 'name', title: t('Organization') }, { key: 'status', title: t('Status') }, { key: 'plan', title: t('Current plan') }, { key: 'users', title: t('Users') },
          { key: 'go', title: '', render: (o) => <Button kind="ghost" onClick={() => set.mutate(o)}>{o.status === 'active' ? t('Suspend') : t('Reactivate')}</Button> },
        ]} />
      </Card>
    </>
  );
}
