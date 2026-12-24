import { useMemo, useState, type ButtonHTMLAttributes, type FormEvent, type ReactNode } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api } from './api/client';
import type { paths } from './api/schema';
import { t } from './i18n';

export function useGet<T = any>(path: keyof paths, opts: Parameters<typeof api>[2] = {}, enabled = true) {
  return useQuery<T>({ queryKey: [path, opts.path, opts.query], queryFn: () => api<T>('GET', path, opts), enabled });
}

/** The product name has one home: PRODUCT_NAME on the server. */
export const useProduct = (): string => useGet('/api/config').data?.product_name ?? '';

/** A change that refreshes everything on screen afterwards. */
export function useAction<V = void, R = any>(fn: (value: V) => Promise<R>, done?: (result: R) => void) {
  const client = useQueryClient();
  return useMutation({ mutationFn: fn, onSuccess: (r) => { client.invalidateQueries(); done?.(r); } });
}

export const Button = ({ kind = 'primary', className = '', ...props }: ButtonHTMLAttributes<HTMLButtonElement> & { kind?: 'primary' | 'ghost' | 'danger' }) => (
  <button type="button" {...props} className={`rounded-md px-3 py-1.5 text-sm font-medium transition disabled:opacity-40 ${
    { primary: 'bg-teal-800 text-white hover:bg-teal-700',
      ghost: 'border border-stone-300 bg-white text-stone-700 hover:bg-stone-100',
      danger: 'border border-red-300 bg-white text-red-700 hover:bg-red-50' }[kind]} ${className}`} />
);

export const Card = ({ title, actions, children, className = '' }: { title?: ReactNode; actions?: ReactNode; children: ReactNode; className?: string }) => (
  <section className={`rounded-xl border border-stone-200 bg-white p-4 shadow-sm ${className}`}>
    {(title || actions) && (
      <header className="mb-3 flex flex-wrap items-center justify-between gap-2">
        <h2 className="font-semibold text-stone-800">{title}</h2>
        <div className="flex flex-wrap gap-2">{actions}</div>
      </header>
    )}
    {children}
  </section>
);

export const Heading = ({ title, sub, actions }: { title: ReactNode; sub?: ReactNode; actions?: ReactNode }) => (
  <div className="mb-5 flex flex-wrap items-end justify-between gap-3">
    <div>
      <h1 className="text-2xl font-semibold text-stone-900">{title}</h1>
      {sub && <p className="mt-1 text-sm text-stone-500">{sub}</p>}
    </div>
    <div className="flex flex-wrap gap-2">{actions}</div>
  </div>
);

export const ErrorNote = ({ error }: { error: unknown }) =>
  error ? <p role="alert" className="my-2 rounded-md bg-red-50 px-3 py-2 text-sm text-red-800">{(error as Error).message}</p> : null;

export const Wait = ({ q }: { q: { isLoading: boolean; error: unknown } }) =>
  q.isLoading ? <p className="text-sm text-stone-500">{t('Loading…')}</p> : <ErrorNote error={q.error} />;

export const inputClass = 'w-full rounded-md border border-stone-300 bg-white px-2.5 py-1.5 text-sm focus:border-teal-700 focus:outline-2 focus:outline-teal-700/30';

export type Field = {
  name: string; label: string; type?: 'text' | 'email' | 'password' | 'date' | 'number' | 'textarea' | 'select' | 'checkbox' | 'file' | 'multi';
  options?: { value: string | number; label: string }[]; required?: boolean; min?: number; max?: number; wide?: boolean;
};

/** Schema-driven form: every create/edit screen uses this, so validation and errors behave the same. */
export function Form({ fields, initial = {}, submit, onSubmit, pending, error, onCancel }: {
  fields: Field[]; initial?: Record<string, any>; submit: string; pending?: boolean; error?: unknown;
  onSubmit: (values: Record<string, any>) => void; onCancel?: () => void;
}) {
  const [values, setValues] = useState<Record<string, any>>(initial);
  const set = (name: string, value: any) => setValues((v) => ({ ...v, [name]: value }));
  const send = (e: FormEvent) => {
    e.preventDefault();
    const out: Record<string, any> = {};
    for (const f of fields) {
      let v = values[f.name];
      if (f.type === 'checkbox') v = !!v;
      else if (f.type === 'number') v = v === '' || v == null ? null : Number(v); // Number(null) is 0
      else if (f.type === 'select') v = v === '' || v == null ? null : typeof f.options?.[0]?.value === 'number' ? Number(v) : v;
      else if (f.type === 'date') v = v || null;
      else if (f.type === 'multi') v = v ?? [];
      else if (f.type !== 'file') v = v ?? '';
      out[f.name] = v;
    }
    onSubmit(out);
  };
  return (
    <form onSubmit={send} className="grid gap-3 sm:grid-cols-2">
      {fields.map((f) => {
        const common = { id: f.name, required: f.required, className: inputClass };
        return (
          <label key={f.name} className={`block text-sm ${f.wide || f.type === 'textarea' ? 'sm:col-span-2' : ''}`}>
            <span className="mb-1 block font-medium text-stone-600">{f.label}{f.required && ' *'}</span>
            {f.type === 'textarea' ? (
              <textarea {...common} rows={4} value={values[f.name] ?? ''} onChange={(e) => set(f.name, e.target.value)} />
            ) : f.type === 'select' ? (
              <select {...common} value={values[f.name] ?? ''} onChange={(e) => set(f.name, e.target.value)}>
                <option value="">—</option>
                {f.options?.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
              </select>
            ) : f.type === 'multi' ? (
              <select {...common} multiple size={7} value={(values[f.name] ?? []).map(String)}
                onChange={(e) => set(f.name, [...e.target.selectedOptions].map((o) => Number(o.value)))}>
                {f.options?.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}
              </select>
            ) : f.type === 'checkbox' ? (
              <input type="checkbox" id={f.name} checked={!!values[f.name]} onChange={(e) => set(f.name, e.target.checked)} className="size-4 accent-teal-800" />
            ) : f.type === 'file' ? (
              <input {...common} type="file" onChange={(e) => set(f.name, e.target.files?.[0])} />
            ) : (
              <input {...common} type={f.type ?? 'text'} min={f.min} max={f.max} value={values[f.name] ?? ''} onChange={(e) => set(f.name, e.target.value)} />
            )}
          </label>
        );
      })}
      <div className="sm:col-span-2">
        <ErrorNote error={error} />
        <div className="flex gap-2">
          <button type="submit" disabled={pending} className="rounded-md bg-teal-800 px-4 py-1.5 text-sm font-medium text-white hover:bg-teal-700 disabled:opacity-40">{submit}</button>
          {onCancel && <Button kind="ghost" onClick={onCancel}>{t('Cancel')}</Button>}
        </div>
      </div>
    </form>
  );
}

// Status colours are reserved for state and always come with a word, never colour alone.
export const STATUS_COLORS: Record<string, string> = {
  compliant: '#0ca30c', deficient: '#d03b3b', incomplete: '#fab219', not_applicable: '#8a8985',
  Low: '#0ca30c', Medium: '#fab219', High: '#ec835a', Critical: '#d03b3b',
};

export const STATUS_LABELS: Record<string, string> = {
  compliant: 'Compliant', deficient: 'Deficient', incomplete: 'Incomplete', not_applicable: 'Not applicable',
  draft: 'Draft', in_review: 'In review', approved: 'Approved', published: 'Published', retired: 'Retired',
  unaddressed: 'Unaddressed', accepted: 'Accepted', avoided: 'Avoided', mitigated: 'Mitigated',
  todo: 'To do', doing: 'In progress', done: 'Done', edited: 'Edited', rejected: 'Rejected',
  scope: 'Scope', assess: 'Assess', review: 'Review', authorize: 'Authorize', authorized: 'Authorized',
};
export const label = (value: string) => t(STATUS_LABELS[value] ?? value);

export const Badge = ({ value }: { value: string }) => (
  <span className="inline-flex items-center gap-1.5 whitespace-nowrap rounded-full border border-stone-200 bg-stone-50 px-2 py-0.5 text-xs font-medium text-stone-700">
    <span className="size-2 rounded-full" style={{ background: STATUS_COLORS[value] ?? '#0f766e' }} />{label(value)}
  </span>
);

export const Stat = ({ name, value, color }: { name: string; value: ReactNode; color?: string }) => (
  <div className="rounded-xl border border-stone-200 bg-white p-4 shadow-sm">
    <p className="flex items-center gap-1.5 text-sm text-stone-500">
      {color && <span className="size-2 rounded-full" style={{ background: color }} />}{name}
    </p>
    <p className="mt-1 text-3xl font-semibold text-stone-900">{value}</p>
  </div>
);

export type Column<T> = { key: string; title: string; render?: (row: T) => ReactNode; value?: (row: T) => unknown };

export function DataTable<T extends Record<string, any>>({ rows, columns, empty }: { rows: T[]; columns: Column<T>[]; empty?: string }) {
  const [filter, setFilter] = useState('');
  const [sort, setSort] = useState<{ key: string; dir: 1 | -1 } | null>(null);
  const value = (row: T, c: Column<T>) => (c.value ? c.value(row) : row[c.key]);
  const shown = useMemo(() => {
    const needle = filter.toLowerCase();
    let out = rows.filter((r) => !needle || columns.some((c) => String(value(r, c) ?? '').toLowerCase().includes(needle)));
    const column = columns.find((c) => c.key === sort?.key);
    if (column && sort)
      out = [...out].sort((a, b) => sort.dir * String(value(a, column) ?? '').localeCompare(String(value(b, column) ?? ''), undefined, { numeric: true }));
    return out;
  }, [rows, columns, filter, sort]);
  return (
    <div>
      <input aria-label={t('Filter')} placeholder={t('Filter')} value={filter} onChange={(e) => setFilter(e.target.value)} className={`${inputClass} mb-2 max-w-xs`} />
      <div className="overflow-x-auto">
        <table className="w-full text-left text-sm">
          <thead>
            <tr className="border-b border-stone-200 text-stone-500">
              {columns.map((c) => (
                <th key={c.key} className="py-2 pr-3 font-medium" aria-sort={sort?.key === c.key ? (sort.dir === 1 ? 'ascending' : 'descending') : undefined}>
                  <button type="button" onClick={() => setSort((s) => ({ key: c.key, dir: s?.key === c.key && s.dir === 1 ? -1 : 1 }))}>
                    {c.title}{sort?.key === c.key ? (sort.dir === 1 ? ' ↑' : ' ↓') : ''}
                  </button>
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {shown.map((row, i) => (
              <tr key={row.id ?? i} className="border-b border-stone-100 align-top hover:bg-stone-50">
                {columns.map((c) => <td key={c.key} className="py-2 pr-3">{c.render ? c.render(row) : String(row[c.key] ?? '')}</td>)}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {!shown.length && <p className="py-4 text-center text-sm text-stone-500">{empty ?? t('Nothing to show yet.')}</p>}
    </div>
  );
}

export function Tabs({ tabs }: { tabs: { name: string; content: () => ReactNode }[] }) {
  const [active, setActive] = useState(0);
  return (
    <div>
      <div role="tablist" className="mb-4 flex flex-wrap gap-1 border-b border-stone-200">
        {tabs.map((tab, i) => (
          <button key={tab.name} role="tab" type="button" aria-selected={i === active} onClick={() => setActive(i)}
            className={`-mb-px border-b-2 px-3 py-2 text-sm font-medium ${i === active ? 'border-teal-800 text-teal-900' : 'border-transparent text-stone-500 hover:text-stone-800'}`}>
            {tab.name}
          </button>
        ))}
      </div>
      {tabs[active]?.content()}
    </div>
  );
}
