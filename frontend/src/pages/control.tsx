import { useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { api, url } from '../api/client';
import { t } from '../i18n';
import { useSession } from '../session';
import { Badge, Button, Card, ErrorNote, Form, Heading, label, Tabs, useAction, useGet, Wait } from '../ui';
import { DraftCard } from './assistant';
import { options } from './systems';

export function ControlPage() {
  const id = Number(useParams().id);
  const q = useGet('/api/assessments/{assessment_id}', { path: { assessment_id: id } });
  if (!q.data) return <Wait q={q} />;
  return <Control key={id} a={q.data} />;
}

function Control({ a }: { a: any }) {
  const { can } = useSession();
  const users = useGet<any[]>('/api/users');
  const mappings = useGet<any[]>('/api/mappings', { query: { control_pk: a.control_pk } });
  const [draft, setDraft] = useState<any>(null);
  const path = { assessment_id: a.id };
  const editable = !a.inherited_from && can('assessments', 'edit');

  const save = useAction((v: any) => api('PATCH', '/api/assessments/{assessment_id}', { path, body: v }));
  const submit = useAction(() => api('POST', '/api/assessments/{assessment_id}/submit', { path }));
  const approve = useAction(() => api('POST', '/api/assessments/{assessment_id}/approve', { path }));
  const reject = useAction(() => api('POST', '/api/assessments/{assessment_id}/reject', { path }));
  const comment = useAction((v: any) => api('POST', '/api/assessments/{assessment_id}/comments', { path, body: v }));
  const upload = useAction((v: any) => {
    const body = new FormData();
    body.append('file', v.file);
    return api('POST', '/api/assessments/{assessment_id}/evidence', { path, body });
  });
  const remove = useAction((evidence: number) => api('DELETE', '/api/evidence/{evidence_id}', { path: { evidence_id: evidence } }));
  const write = useAction(() => api('POST', '/api/ai/draft-statement', { body: { assessment_id: a.id } }), setDraft);
  const check = useAction((evidence: number) => api('POST', '/api/ai/review-evidence', { body: { evidence_id: evidence } }), setDraft);

  const details = () => (
    <div className="grid gap-4">
      <Card title={t('Control text')}>
        <p className="whitespace-pre-line text-sm text-stone-800">{a.control.statement || t('This control has no statement text.')}</p>
      </Card>
      {a.control.guidance && <Card title={t('Guidance')}><p className="whitespace-pre-line text-sm text-stone-700">{a.control.guidance}</p></Card>}
      {!!mappings.data?.length && (
        <Card title={t('Mappings')}>
          <ul className="text-sm">{mappings.data.map((m) => <li key={m.id}>{m.source_id} → {m.target_id} ({m.relation})</li>)}</ul>
        </Card>
      )}
    </div>
  );

  const assessment = () => (
    <div className="grid gap-4">
      <div className="flex flex-wrap items-center gap-4 text-sm">
        <span>{t('Target maturity')}: <b>{a.target_maturity}</b></span>
        <span>{t('Assessed maturity')}: <b>{a.maturity ?? '—'}</b></span>
        <span>{t('Difference')}: <b>{a.gap ?? '—'}</b></span>
        <span className="flex items-center gap-1">{t('Review')}: <Badge value={a.review_state} /></span>
      </div>
      {a.ai_generated && <p className="rounded-md bg-violet-50 px-3 py-2 text-sm text-violet-900">{t('The statement started as an AI draft that a person accepted.')}</p>}
      <Card title={t('Assessment')} actions={editable && can('ai', 'create') &&
        <Button kind="ghost" disabled={write.isPending} onClick={() => write.mutate()}>{t('AI draft statement')}</Button>}>
        <ErrorNote error={write.error} />
        {draft?.feature === 'draft_statement' && <DraftCard draft={draft} onDone={() => setDraft(null)} />}
        {editable ? (
          <Form key={a.updated_at} initial={a} submit={t('Save')} error={save.error} pending={save.isPending} onSubmit={(v) => save.mutate(v)} fields={[
            { name: 'status', label: t('Status'), type: 'select', required: true, options: ['incomplete', 'compliant', 'deficient', 'not_applicable'].map((s) => ({ value: s, label: label(s) })) },
            { name: 'owner_id', label: t('Owner'), type: 'select', options: options(users.data) },
            { name: 'maturity', label: t('Assessed maturity (0 to 5)'), type: 'number', min: 0, max: 5 },
            { name: 'target_maturity', label: t('Target maturity'), type: 'number', min: 0, max: 5 },
            { name: 'priority', label: t('Priority control'), type: 'checkbox' },
            { name: 'statement', label: t('Implementation statement'), type: 'textarea' }]} />
        ) : <p className="whitespace-pre-line text-sm">{a.statement || t('No statement yet.')}</p>}
        <div className="mt-3 flex gap-2">
          {editable && a.review_state === 'draft' && <Button kind="ghost" onClick={() => submit.mutate()}>{t('Submit for review')}</Button>}
          {!a.inherited_from && a.review_state === 'in_review' && can('assessments', 'create') && <>
            <Button onClick={() => approve.mutate()}>{t('Approve')}</Button>
            <Button kind="danger" onClick={() => reject.mutate()}>{t('Return')}</Button>
          </>}
        </div>
        <ErrorNote error={submit.error || approve.error || reject.error} />
      </Card>
      <Card title={t('Comments')}>
        <ul className="mb-3 space-y-2 text-sm">{a.comments.map((c: any) => <li key={c.id}><b>{c.user}</b> <span className="text-stone-500">{c.at.slice(0, 10)}</span><br />{c.body}</li>)}</ul>
        {editable && <Form key={a.comments.length} submit={t('Add comment')} error={comment.error} onSubmit={(v) => comment.mutate(v)} fields={[{ name: 'body', label: t('Comment'), type: 'textarea', required: true }]} />}
      </Card>
      <Card title={t('History')}>
        <ul className="space-y-1 text-sm">{a.history.map((h: any) => <li key={h.id}><span className="text-stone-500">{h.at.slice(0, 16).replace('T', ' ')}</span> {h.user}: {label(h.snapshot.status)}, {t('Maturity')} {h.snapshot.maturity ?? '—'}, {label(h.snapshot.review_state)}</li>)}</ul>
      </Card>
    </div>
  );

  const inheritance = () => (
    <Card title={t('Inheritance')}>
      <p className="text-sm">{a.inherited_from
        ? <>{t('Inherited from')} <Link className="underline" to={`/app/systems/${a.inherited_from}`}>{a.inherited_from_name}</Link>. {t('Changes are made on the shared service and flow here automatically.')}</>
        : t('This control is managed on this system. It is not inherited.')}</p>
    </Card>
  );

  const evidence = () => (
    <Card title={t('Evidence')}>
      <ErrorNote error={check.error || remove.error} />
      {draft?.feature === 'review_evidence' && <DraftCard draft={draft} onDone={() => setDraft(null)} />}
      <ul className="mb-4 divide-y divide-stone-100 text-sm">
        {a.evidence.map((e: any) => (
          <li key={e.id} className="flex flex-wrap items-center gap-2 py-2">
            {can('evidence') ? <a className="font-medium text-teal-800 underline" href={url('/api/evidence/{evidence_id}/download', { path: { evidence_id: e.id } })}>{e.filename}</a> : e.filename}
            <span className="text-stone-500">{Math.ceil(e.size / 1024)} KB · {e.uploaded_by_name} · {e.at.slice(0, 10)}</span>
            <span className="ml-auto flex gap-2">
              {editable && can('ai', 'create') && <Button kind="ghost" disabled={check.isPending} onClick={() => check.mutate(e.id)}>{t('AI review')}</Button>}
              {!a.inherited_from && can('evidence', 'delete') && <Button kind="danger" onClick={() => confirm(t('Delete this evidence?')) && remove.mutate(e.id)}>{t('Delete')}</Button>}
            </span>
          </li>
        ))}
        {!a.evidence.length && <li className="py-2 text-stone-500">{t('No evidence attached.')}</li>}
      </ul>
      {!a.inherited_from && can('evidence', 'create') && (
        <Form key={a.evidence.length} submit={t('Upload')} error={upload.error} pending={upload.isPending} onSubmit={(v) => upload.mutate(v)}
          fields={[{ name: 'file', label: t('File (PDF, image, Office or text, up to 10 MB)'), type: 'file', required: true, wide: true }]} />
      )}
    </Card>
  );

  const nav = (to: number | null, text: string) => to
    ? <Link className="rounded-md border border-stone-300 bg-white px-3 py-1.5 text-sm" to={`/app/assessments/${to}`}>{text}</Link> : null;
  return (
    <>
      <p className="mb-2 text-sm"><Link className="text-teal-800 underline" to={`/app/systems/${a.system.id}`}>← {a.system.name}</Link></p>
      <Heading title={`${a.control_id} ${a.title}`}
        sub={`${t('System')}: ${a.system.name} · ${t('Profile')}: ${a.system.profile}${a.inherited_from_name ? ` · ${t('Inherited from')} ${a.inherited_from_name}` : ''}`}
        actions={<><Badge value={a.status} />{nav(a.previous_id, `‹ ${t('Previous')}`)}{nav(a.next_id, `${t('Next')} ›`)}</>} />
      <Tabs tabs={[
        { name: t('Details'), content: details },
        { name: t('Assessment'), content: assessment },
        { name: t('Inheritance'), content: inheritance },
        { name: `${t('Evidence')} (${a.evidence.length})`, content: evidence },
      ]} />
    </>
  );
}
