import { useState } from 'react';
import { api, url } from '../api/client';
import { t } from '../i18n';
import { useSession } from '../session';
import { Badge, Button, Card, ErrorNote, Form, Heading, inputClass, label, useAction, useGet, Wait, type Field } from '../ui';
import { DraftCard } from './assistant';
import { download, options } from './systems';

const frameworkOptions = (list: any[] = []) => list.map((f) => ({ value: f.id as number, label: `${f.name} ${f.version}` }));

export function Frameworks() {
  const { can } = useSession();
  const frameworks = useGet<any[]>('/api/frameworks');
  const [chosen, setChosen] = useState<number>(0);
  const [search, setSearch] = useState('');
  const [family, setFamily] = useState('');
  const [page, setPage] = useState(0);
  const [panel, setPanel] = useState<'' | 'import' | 'map' | 'new' | 'control'>('');
  const [draft, setDraft] = useState<any>(null);
  const id = chosen || frameworks.data?.[0]?.id;
  const controls = useGet('/api/frameworks/{framework_id}/controls',
    { path: { framework_id: id }, query: { q: search, family, offset: page * 25, limit: 25 } }, !!id);

  const form = (values: Record<string, any>) => {
    const body = new FormData();
    for (const [k, v] of Object.entries(values)) if (v !== null && v !== undefined) body.append(k, v);
    return body;
  };
  // A slow save must close only its own panel, not one opened while it was running.
  const close = (done: typeof panel) => setPanel((open) => (open === done ? '' : open));
  const importFramework = useAction((v: any) => api('POST', '/api/frameworks/import', { body: form(v) }), () => close('import'));
  const importMappings = useAction((v: any) => api('POST', '/api/mappings/import', { body: form(v) }));
  const suggest = useAction((v: any) => api('POST', '/api/ai/suggest-mappings', { body: v }), setDraft);
  const remove = useAction((fid: number) => api('DELETE', '/api/frameworks/{framework_id}', { path: { framework_id: fid } }), () => setChosen(0));

  const create = useAction((v: any) => api('POST', '/api/frameworks', { body: v }), (f) => { setChosen(f.id); setFamily(''); setPage(0); close('new'); });
  const addControl = useAction((v: any) => api('POST', '/api/frameworks/{framework_id}/controls', { path: { framework_id: id }, body: v }), () => close('control'));

  const current = frameworks.data?.find((f) => f.id === id);
  return (
    <>
      <Heading title={t('Frameworks and controls')} actions={can('frameworks', 'create') && <>
        <Button kind="ghost" onClick={() => setPanel(panel === 'new' ? '' : 'new')}>{t('New framework')}</Button>
        {current?.custom && <Button kind="ghost" onClick={() => setPanel(panel === 'control' ? '' : 'control')}>{t('Add control')}</Button>}
        <Button kind="ghost" onClick={() => setPanel(panel === 'import' ? '' : 'import')}>{t('Import framework')}</Button>
        <Button kind="ghost" onClick={() => setPanel(panel === 'map' ? '' : 'map')}>{t('Mappings')}</Button>
      </>} />
      {panel === 'new' && (
        <Card title={t('New framework')} className="mb-4">
          <Form submit={t('Create')} error={create.error} pending={create.isPending} onSubmit={(v) => create.mutate(v)} onCancel={() => setPanel('')} fields={[
            { name: 'name', label: t('Name'), required: true }, { name: 'key', label: t('Short key'), required: true },
            { name: 'version', label: t('Version'), required: true }, { name: 'source', label: t('Source publication') }]} />
        </Card>
      )}
      {panel === 'control' && current?.custom && (
        <Card title={t('Add control to {name}', { name: current.name })} className="mb-4">
          <Form key={current.control_count} submit={t('Add control')} error={addControl.error} pending={addControl.isPending} onSubmit={(v) => addControl.mutate(v)} onCancel={() => setPanel('')} fields={[
            { name: 'control_id', label: t('Control ID'), required: true }, { name: 'title', label: t('Title'), required: true },
            { name: 'family', label: t('Family') }, { name: 'statement', label: t('Control statement'), type: 'textarea' }]} />
        </Card>
      )}
      {panel === 'import' && (
        <Card title={t('Import framework')} className="mb-4">
          <p className="mb-3 text-sm text-stone-600">{t('CSV or JSON with columns control_id, title, statement, family, guidance, parent_control_id, baselines. Import only text you are allowed to use, from the official publication.')}</p>
          <Form submit={t('Import')} error={importFramework.error} pending={importFramework.isPending} onSubmit={(v) => importFramework.mutate(v)} fields={[
            { name: 'name', label: t('Name'), required: true }, { name: 'key', label: t('Short key'), required: true },
            { name: 'version', label: t('Version'), required: true }, { name: 'source', label: t('Source publication'), required: true },
            { name: 'source_url', label: t('Source URL') }, { name: 'file', label: t('File'), type: 'file', required: true }]} />
        </Card>
      )}
      {panel === 'map' && (
        <div className="mb-4 grid gap-4 lg:grid-cols-2">
          <Card title={t('Import mappings')}>
            <p className="mb-3 text-sm text-stone-600">{t('CSV with columns source_id, target_id, relation (equivalent or related), source_note.')}</p>
            <Form submit={t('Import')} error={importMappings.error} onSubmit={(v) => importMappings.mutate(v)} fields={[
              { name: 'source_framework', label: t('From'), type: 'select', required: true, options: frameworkOptions(frameworks.data) },
              { name: 'target_framework', label: t('To'), type: 'select', required: true, options: frameworkOptions(frameworks.data) },
              { name: 'file', label: t('File'), type: 'file', required: true, wide: true }]} />
            {importMappings.data && <p className="mt-2 text-sm">{t('{added} added, {unknown} unknown.', { added: importMappings.data.added, unknown: importMappings.data.unknown.length })}</p>}
          </Card>
          {can('ai', 'create') && (
            <Card title={t('AI mapping suggestions')}>
              <Form submit={t('Suggest')} error={suggest.error} pending={suggest.isPending} onSubmit={(v) => suggest.mutate(v)} fields={[
                { name: 'source_framework', label: t('From'), type: 'select', required: true, options: frameworkOptions(frameworks.data) },
                { name: 'target_framework', label: t('To'), type: 'select', required: true, options: frameworkOptions(frameworks.data) },
                { name: 'family', label: t('Family starts with (optional)') }]} />
              {draft && <DraftCard draft={draft} onDone={() => setDraft(null)} />}
            </Card>
          )}
        </div>
      )}
      <Wait q={frameworks} />
      <Card title={t('All frameworks')} className="mb-4">
        <div className="overflow-x-auto">
          <table className="w-full text-left text-sm">
            <thead><tr className="border-b border-stone-200 text-stone-500">
              {[t('Framework'), t('Version'), t('Controls'), t('Baselines'), t('Source'), t('Download')].map((h) => <th key={h} className="py-2 pr-3 font-medium">{h}</th>)}
            </tr></thead>
            <tbody>
              {frameworks.data?.map((f) => (
                <tr key={f.id} className="border-b border-stone-100 align-top">
                  <td className="py-2 pr-3"><button type="button" className="text-left font-medium text-teal-800 underline" onClick={() => { setChosen(f.id); setFamily(''); setPage(0); }}>{f.name}</button></td>
                  <td className="py-2 pr-3">{f.version}</td>
                  <td className="py-2 pr-3">{f.control_count}</td>
                  <td className="py-2 pr-3">{f.baselines.map((b: any) => `${b.name} (${b.size})`).join(', ') || '—'}</td>
                  <td className="py-2 pr-3">{f.source_url ? <a className="underline" href={f.source_url} target="_blank" rel="noreferrer">{t('Official source')}</a> : f.source || '—'}{f.retrieved_on && <span className="block text-xs text-stone-500">{t('Retrieved')} {f.retrieved_on}</span>}</td>
                  <td className="py-2"><a className={`${download} inline-block whitespace-nowrap`} aria-label={`${t('Download CSV')}: ${f.name} ${f.version}`} href={url('/api/frameworks/{framework_id}/controls.csv', { path: { framework_id: f.id } })}>{t('Download CSV')}</a></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>
      <Card>
        <div className="mb-3 flex flex-wrap gap-2">
          <select aria-label={t('Framework')} className={`${inputClass} max-w-xs`} value={id ?? ''} onChange={(e) => { setChosen(Number(e.target.value)); setFamily(''); setPage(0); }}>
            {frameworks.data?.map((f) => <option key={f.id} value={f.id}>{f.name} {f.version}</option>)}
          </select>
          <select aria-label={t('Family')} className={`${inputClass} max-w-xs`} value={family} onChange={(e) => { setFamily(e.target.value); setPage(0); }}>
            <option value="">{t('All families')}</option>
            {controls.data?.families.map((f: string) => <option key={f}>{f}</option>)}
          </select>
          <input aria-label={t('Search')} placeholder={t('Search')} className={`${inputClass} max-w-xs`} value={search} onChange={(e) => { setSearch(e.target.value); setPage(0); }} />
        </div>
        {current && (
          <p className="mb-3 text-sm text-stone-500">
            {current.control_count} {t('controls')} · {t('Target maturity')} {current.target_maturity} · {t('Source')}: {current.source || '—'}
            {current.retrieved_on && ` · ${t('Retrieved')} ${current.retrieved_on}`}
            {current.baselines.length > 0 && ` · ${current.baselines.map((b: any) => `${b.name} (${b.size})`).join(', ')}`}
            {current.custom && can('frameworks', 'delete') && <Button kind="danger" className="ml-2" onClick={() => confirm(t('Delete this framework?')) && remove.mutate(current.id)}>{t('Delete')}</Button>}
          </p>
        )}
        <ErrorNote error={remove.error} />
        <ul className="divide-y divide-stone-100">
          {controls.data?.items.map((c: any) => (
            <li key={c.id} className="py-2">
              <details>
                <summary className="cursor-pointer text-sm"><b>{c.control_id}</b> {c.title} {c.withdrawn && <span className="text-stone-400">({t('withdrawn')})</span>}</summary>
                <div className="mt-2 space-y-2 pl-4 text-sm text-stone-700">
                  <p className="text-stone-500">{[c.family, c.parent_control_id && `${t('Enhancement of')} ${c.parent_control_id}`].filter(Boolean).join(' · ')}</p>
                  <p className="whitespace-pre-wrap">{c.statement || t('This control has no statement text.')}</p>
                  {c.guidance && <><p className="font-semibold">{t('Guidance')}</p><p className="whitespace-pre-wrap">{c.guidance}</p></>}
                </div>
              </details>
            </li>
          ))}
        </ul>
        {controls.data && (
          <div className="mt-3 flex items-center gap-2 text-sm">
            <Button kind="ghost" disabled={!page} onClick={() => setPage(page - 1)}>‹ {t('Previous')}</Button>
            <span>{page * 25 + 1}–{Math.min((page + 1) * 25, controls.data.total)} / {controls.data.total}</span>
            <Button kind="ghost" disabled={(page + 1) * 25 >= controls.data.total} onClick={() => setPage(page + 1)}>{t('Next')} ›</Button>
          </div>
        )}
      </Card>
    </>
  );
}

/** Pick catalog controls by ID, for policies. */
function ControlPicker({ picked, setPicked }: { picked: any[]; setPicked: (v: any[]) => void }) {
  const frameworks = useGet<any[]>('/api/frameworks');
  const [search, setSearch] = useState('');
  const [framework, setFramework] = useState(0);
  const id = framework || frameworks.data?.[0]?.id;
  const found = useGet('/api/frameworks/{framework_id}/controls', { path: { framework_id: id }, query: { q: search, limit: 8 } }, !!id && search.length > 1);
  return (
    <div className="mb-3 text-sm">
      <p className="font-medium text-stone-600">{t('Controls this policy addresses')}</p>
      <div className="my-1 flex flex-wrap gap-1">
        {picked.map((c) => <button key={c.id} type="button" className="rounded bg-teal-50 px-2 py-0.5 text-xs" onClick={() => setPicked(picked.filter((x) => x.id !== c.id))}>{c.control_id} ✕</button>)}
      </div>
      <select aria-label={t('Framework')} className={`${inputClass} mr-2 max-w-xs`} value={id ?? ''} onChange={(e) => setFramework(Number(e.target.value))}>
        {frameworks.data?.map((f) => <option key={f.id} value={f.id}>{f.name} {f.version}</option>)}
      </select>
      <input className={`${inputClass} max-w-sm`} placeholder={t('Search controls, e.g. AC-2')} value={search} onChange={(e) => setSearch(e.target.value)} />
      {search.length > 1 && found.data?.items.map((c: any) => (
        <button key={c.id} type="button" className="block py-0.5 text-left text-teal-800 underline"
          onClick={() => { if (!picked.some((x) => x.id === c.id)) setPicked([...picked, c]); setSearch(''); }}>{c.control_id} {c.title}</button>
      ))}
    </div>
  );
}

export function Policies() {
  const { can } = useSession();
  const q = useGet<any[]>('/api/policies');
  const users = useGet<any[]>('/api/users');
  const [editing, setEditing] = useState<any>(null);
  const [picked, setPicked] = useState<any[]>([]);
  const [draft, setDraft] = useState<any>(null);
  const [applied, setApplied] = useState<any>(null);

  const open = (p: any) => { setEditing(p); setPicked(p.controls ?? []); };
  const save = useAction((v: any) => {
    const control_pks = picked.map((c) => c.id);
    if (!editing.id) return api('POST', '/api/policies', { body: { ...v, control_pks } });
    const body = { ...v, control_pks, body: v.body === editing.versions[0]?.body ? null : v.body };
    return api('PATCH', '/api/policies/{policy_id}', { path: { policy_id: editing.id }, body });
  }, () => setEditing(null));
  const apply = useAction((id: number) => api('POST', '/api/policies/{policy_id}/apply', { path: { policy_id: id } }), setApplied);
  const write = useAction(() => api('POST', '/api/ai/draft-policy', { body: { control_pks: picked.map((c) => c.id) } }), (d) => { setDraft(d); setEditing(null); });

  const fields: Field[] = [
    { name: 'name', label: t('Name'), required: true },
    { name: 'owner_id', label: t('Owner'), type: 'select', options: options(users.data) },
    { name: 'review_due', label: t('Next review date'), type: 'date' },
    ...(editing?.id ? [
      { name: 'status', label: t('Status'), type: 'select', required: true, options: ['draft', 'published', 'retired'].map((s) => ({ value: s, label: label(s) })) },
      { name: 'assessment_status', label: t('Assessment result'), type: 'select', required: true, options: ['incomplete', 'compliant', 'deficient'].map((s) => ({ value: s, label: label(s) })) },
      { name: 'maturity', label: t('Maturity'), type: 'number', min: 0, max: 5 },
    ] as Field[] : []),
    { name: 'body', label: t('Policy text'), type: 'textarea' },
  ];
  return (
    <>
      <Heading title={t('Policies')} sub={t('Assess a policy once, then apply the result to every system that uses its controls.')}
        actions={can('policies', 'create') && <Button onClick={() => open({})}>{t('New policy')}</Button>} />
      {editing && (
        <Card title={editing.id ? t('Edit policy') : t('New policy')} className="mb-4">
          <ControlPicker picked={picked} setPicked={setPicked} />
          {!editing.id && can('ai', 'create') && <Button kind="ghost" className="mb-3" disabled={!picked.length || write.isPending} onClick={() => write.mutate()}>{t('AI draft from these controls')}</Button>}
          <ErrorNote error={write.error} />
          <Form key={editing.id ?? 'new'} initial={{ ...editing, body: editing.versions?.[0]?.body }} fields={fields} submit={t('Save')} error={save.error} onSubmit={(v) => save.mutate(v)} onCancel={() => setEditing(null)} />
          {editing.versions && <p className="mt-2 text-xs text-stone-500">{t('Versions')}: {editing.versions.map((v: any) => `v${v.version} (${v.at.slice(0, 10)}${v.ai_generated ? ', AI' : ''})`).join(' · ')}</p>}
        </Card>
      )}
      {draft && <DraftCard draft={draft} onDone={() => setDraft(null)} />}
      {applied && <p className="mb-3 rounded-md bg-teal-50 p-3 text-sm">{t('Updated {n} assessments across {s} systems.', { n: applied.updated, s: applied.systems })}</p>}
      <ErrorNote error={apply.error} />
      <Wait q={q} />
      <div className="grid gap-3">
        {q.data?.map((p) => (
          <Card key={p.id} title={p.name} actions={<>
            {can('policies', 'edit') && <Button kind="ghost" onClick={() => { open(p); window.scrollTo(0, 0); }}>{t('Edit')}</Button>}
            {can('assessments', 'create') && <Button disabled={p.status !== 'published'} onClick={() => apply.mutate(p.id)}>{t('Apply to systems')}</Button>}
          </>}>
            <p className="flex flex-wrap items-center gap-3 text-sm text-stone-600">
              <Badge value={p.status} /><Badge value={p.assessment_status} />
              <span>v{p.current_version}</span><span>{t('Owner')}: {p.owner || '—'}</span>
              <span className={p.review_overdue ? 'font-semibold text-red-700' : ''}>{t('Next review date')}: {p.review_due ?? '—'}</span>
              <span>{t('Systems using it')}: {p.systems_using}</span>
              <span>{p.controls.map((c: any) => c.control_id).join(', ')}</span>
            </p>
          </Card>
        ))}
      </div>
    </>
  );
}
