import { useState } from 'react';
import { api, url } from '../api/client';
import { t } from '../i18n';
import { useSession } from '../session';
import { Badge, Button, Card, DataTable, ErrorNote, Form, Heading, inputClass, useAction, useGet, Wait } from '../ui';

const APPLIES = ['draft_statement', 'draft_policy', 'suggest_risks', 'gap_analysis', 'suggest_mappings'];

/** An AI draft: labelled, editable, and nothing is saved until a person accepts it. */
export function DraftCard({ draft, onDone }: { draft: any; onDone: () => void }) {
  const [text, setText] = useState(() =>
    draft.feature === 'draft_statement' ? draft.output.statement : JSON.stringify(draft.output, null, 2));
  const [bad, setBad] = useState(false);
  const path = { draft_id: draft.id };
  const accept = useAction((output: unknown) => api('POST', '/api/ai/drafts/{draft_id}/accept', { path, body: { output } }), onDone);
  const reject = useAction(() => api('POST', '/api/ai/drafts/{draft_id}/reject', { path }), onDone);
  const send = () => {
    try {
      const output = draft.feature === 'draft_statement' ? { statement: text } : JSON.parse(text);
      setBad(false);
      accept.mutate(output);
    } catch { setBad(true); }
  };
  return (
    <div className="mb-4 rounded-lg border-2 border-dashed border-violet-300 bg-violet-50 p-3">
      <p className="mb-2 text-sm font-semibold text-violet-900">{t('AI draft — review before saving')} <span className="font-normal">({draft.provider} · {draft.model})</span></p>
      {APPLIES.includes(draft.feature)
        ? <textarea aria-label={t('AI draft')} className={`${inputClass} font-mono`} rows={8} value={text} onChange={(e) => setText(e.target.value)} />
        : <ReviewText output={draft.output} />}
      {bad && <p className="text-sm text-red-700">{t('The edited draft is not valid JSON.')}</p>}
      <ErrorNote error={accept.error || reject.error} />
      <div className="mt-2 flex gap-2">
        <Button onClick={send} disabled={accept.isPending}>{APPLIES.includes(draft.feature) ? t('Accept and save') : t('Mark as reviewed')}</Button>
        <Button kind="ghost" onClick={() => reject.mutate()}>{t('Discard')}</Button>
      </div>
    </div>
  );
}

const ReviewText = ({ output }: { output: any }) => (
  <div className="text-sm text-stone-800">
    <p>{output.summary ?? output.answer}</p>
    {output.supports?.length > 0 && <><p className="mt-2 font-medium">{t('Supports')}</p><ul className="list-disc pl-5">{output.supports.map((s: any, i: number) => <li key={i}>{s.point} ({s.reference})</li>)}</ul></>}
    {output.missing?.length > 0 && <><p className="mt-2 font-medium">{t('Missing')}</p><ul className="list-disc pl-5">{output.missing.map((m: string) => <li key={m}>{m}</li>)}</ul></>}
  </div>
);

export function Assistant() {
  const { can } = useSession();
  const status = useGet('/api/ai/status');
  const drafts = useGet<any[]>('/api/ai/drafts');
  const [answers, setAnswers] = useState<any[]>([]);
  const [open, setOpen] = useState<any>(null);
  const ask = useAction((v: any) => api('POST', '/api/ai/chat', { body: v }), (d) => setAnswers((a) => [d, ...a]));
  const s = status.data;
  return (
    <>
      <Heading title={t('Assistant')} sub={t('Answers come only from your organization’s records and the framework catalog.')} />
      <Wait q={status} />
      {s && (
        <p className="mb-4 rounded-md border border-stone-200 bg-white p-3 text-sm">
          {t('Your data goes to')}: <b>{s.destination}</b> · {t('Model')}: {s.model} · {t('Tokens this month')}: {s.tokens_used} / {s.token_limit}
          {!s.enabled && <b className="text-red-700"> · {t('AI is turned off')}</b>}
        </p>
      )}
      {can('ai', 'create') && (
        <Card title={t('Ask your compliance data')}>
          <Form submit={t('Ask')} error={ask.error} pending={ask.isPending} onSubmit={(v) => ask.mutate(v)} fields={[{ name: 'question', label: t('Question'), required: true, wide: true }]} />
          <ul className="mt-4 space-y-3">
            {answers.map((a) => (
              <li key={a.id} className="rounded-lg bg-violet-50 p-3 text-sm">
                <p className="font-medium">{a.target.question}</p>
                <p className="mt-1 whitespace-pre-line">{a.output.answer}</p>
                <p className="mt-1 text-xs text-stone-600">{t('AI answer')} · {t('Sources')}: {a.output.citations.join('; ') || t('none')}</p>
              </li>
            ))}
          </ul>
        </Card>
      )}
      <Card title={t('Draft history')} className="mt-4">
        {open && <DraftCard key={open.id} draft={open} onDone={() => setOpen(null)} />}
        <DataTable rows={drafts.data ?? []} columns={[
          { key: 'at', title: t('When'), render: (d) => d.at.slice(0, 16).replace('T', ' ') },
          { key: 'feature', title: t('Feature') },
          { key: 'provider', title: t('Provider') },
          { key: 'prompt_version', title: t('Prompt version') },
          { key: 'outcome', title: t('Outcome'), render: (d) => <Badge value={d.outcome} /> },
          { key: 'open', title: '', render: (d) => d.outcome === 'draft' && d.feature !== 'chat' && <Button kind="ghost" onClick={() => setOpen(d)}>{t('Open')}</Button> },
        ]} />
      </Card>
    </>
  );
}

export function Reports() {
  const { can } = useSession();
  const datasets = useGet<Record<string, string[]>>('/api/report-datasets');
  const templates = useGet<any[]>('/api/report-templates');
  const [dataset, setDataset] = useState('');
  const create = useAction((v: any) => api('POST', '/api/report-templates', {
    body: { name: v.name, dataset, fields: String(v.fields).split(',').map((x) => x.trim()).filter(Boolean),
      filters: v.filter_field && v.filter_value ? { [v.filter_field]: v.filter_value } : {} },
  }));
  const remove = useAction((id: number) => api('DELETE', '/api/report-templates/{template_id}', { path: { template_id: id } }));
  const link = 'mr-3 text-teal-800 underline';
  return (
    <>
      <Heading title={t('Reports')} />
      <Card title={t('Export tables')}>
        <ul className="text-sm">
          {Object.keys(datasets.data ?? {}).map((name) => (
            <li key={name} className="py-1"><span className="inline-block w-32 font-medium">{t(name)}</span>
              {['csv', 'pdf'].map((fmt) => <a key={fmt} className={link} href={url('/api/export/{name}.{fmt}', { path: { name, fmt } })}>{fmt.toUpperCase()}</a>)}</li>
          ))}
          <li className="py-1"><span className="inline-block w-32 font-medium">{t('Dashboard')}</span><a className={link} href={url('/api/dashboard.pdf')}>PDF</a></li>
        </ul>
      </Card>
      <Card title={t('Saved report templates')} className="mt-4">
        <ul className="mb-4 text-sm">
          {templates.data?.map((r) => (
            <li key={r.id} className="flex flex-wrap items-center gap-2 py-1">
              <b>{r.name}</b> <span className="text-stone-500">{t(r.dataset)}: {r.fields.join(', ')}</span>
              {['csv', 'pdf'].map((fmt) => <a key={fmt} className={link} href={url('/api/report-templates/{template_id}/run.{fmt}', { path: { template_id: r.id, fmt } })}>{fmt.toUpperCase()}</a>)}
              {can('reports', 'delete') && <Button kind="danger" onClick={() => remove.mutate(r.id)}>{t('Delete')}</Button>}
            </li>
          ))}
        </ul>
        {can('reports', 'create') && (
          <>
            <label className="mb-3 block max-w-xs text-sm font-medium text-stone-600">{t('Dataset')}
              <select className={inputClass} value={dataset} onChange={(e) => setDataset(e.target.value)}>
                <option value="">—</option>{Object.keys(datasets.data ?? {}).map((n) => <option key={n} value={n}>{t(n)}</option>)}
              </select>
            </label>
            {dataset && <Form key={dataset} submit={t('Save template')} error={create.error} onSubmit={(v) => create.mutate(v)}
              initial={{ fields: datasets.data![dataset].join(', ') }} fields={[
                { name: 'name', label: t('Name'), required: true },
                { name: 'fields', label: t('Fields (comma separated)'), required: true },
                { name: 'filter_field', label: t('Filter field'), type: 'select', options: datasets.data![dataset].map((f) => ({ value: f, label: f })) },
                { name: 'filter_value', label: t('Filter contains') }]} />}
          </>
        )}
      </Card>
    </>
  );
}
