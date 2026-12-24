import { Bar, BarChart, CartesianGrid, Cell, LabelList, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { t } from './i18n';
import { label, STATUS_COLORS } from './ui';

export type Series = { key: string; name?: string; color: string };

export function Trend({ data, series }: { data: Record<string, any>[]; series: Series[] }) {
  if (data.length < 2) return <p className="py-8 text-center text-sm text-stone-500">{t('Trends appear after a few days of activity.')}</p>;
  return (
    <>
      <ResponsiveContainer width="100%" height={220}>
        <LineChart data={data} margin={{ top: 8, right: 12, left: -16, bottom: 0 }}>
          <CartesianGrid stroke="#e7e5e4" vertical={false} />
          <XAxis dataKey="day" tickFormatter={(d) => String(d).slice(5)} tick={{ fontSize: 12, fill: '#78716c' }} minTickGap={24} />
          <YAxis allowDecimals={false} tick={{ fontSize: 12, fill: '#78716c' }} />
          <Tooltip />
          {series.length > 1 && <Legend formatter={(v) => <span className="text-xs text-stone-600">{v}</span>} />}
          {series.map((s) => <Line key={s.key} dataKey={s.key} name={s.name ?? label(s.key)} stroke={s.color} strokeWidth={2} dot={false} isAnimationActive={false} />)}
        </LineChart>
      </ResponsiveContainer>
      <details className="mt-1 text-xs text-stone-600">
        <summary className="cursor-pointer">{t('Show as table')}</summary>
        <table className="mt-1 w-full">
          <thead><tr><th className="text-left">{t('Day')}</th>{series.map((s) => <th key={s.key} className="text-right">{s.name ?? label(s.key)}</th>)}</tr></thead>
          <tbody>{data.map((d) => <tr key={d.day}><td>{d.day}</td>{series.map((s) => <td key={s.key} className="text-right">{d[s.key]}</td>)}</tr>)}</tbody>
        </table>
      </details>
    </>
  );
}

export function Levels({ counts }: { counts: Record<string, number> }) {
  const data = Object.entries(counts).map(([name, value]) => ({ name: t(name), key: name, value }));
  return (
    <ResponsiveContainer width="100%" height={220}>
      <BarChart data={data} margin={{ top: 18, right: 8, left: -20, bottom: 0 }}>
        <CartesianGrid stroke="#e7e5e4" vertical={false} />
        <XAxis dataKey="name" tick={{ fontSize: 12, fill: '#57534e' }} />
        <YAxis allowDecimals={false} tick={{ fontSize: 12, fill: '#78716c' }} />
        <Tooltip cursor={{ fill: '#f5f5f4' }} />
        <Bar dataKey="value" name={t('Risks')} radius={[4, 4, 0, 0]} maxBarSize={48} isAnimationActive={false}>
          {data.map((d) => <Cell key={d.key} fill={STATUS_COLORS[d.key]} />)}
          <LabelList dataKey="value" position="top" fill="#44403c" fontSize={12} />
        </Bar>
      </BarChart>
    </ResponsiveContainer>
  );
}

const levelOf = (score: number) => (score >= 17 ? 'Critical' : score >= 10 ? 'High' : score >= 5 ? 'Medium' : 'Low');

export function HeatMap({ matrix, likelihood, impact }: { matrix: number[][]; likelihood: string[]; impact: string[] }) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full border-separate border-spacing-0.5 text-center text-xs">
        <caption className="sr-only">{t('Risk heat map')}</caption>
        <tbody>
          {[4, 3, 2, 1, 0].map((l) => (
            <tr key={l}>
              <th scope="row" className="pr-2 text-right font-medium text-stone-600">{t(likelihood[l])}</th>
              {impact.map((name, i) => {
                const level = levelOf((l + 1) * (i + 1));
                return (
                  <td key={name} title={`${t(likelihood[l])} × ${t(name)}: ${t(level)}`} className="h-12 w-[17%] rounded"
                    style={{ background: `${STATUS_COLORS[level]}${matrix[l][i] ? '66' : '22'}` }}>
                    <span className="block text-base font-semibold text-stone-900">{matrix[l][i] || ''}</span>
                    <span className="text-[10px] text-stone-600">{t(level)}</span>
                  </td>
                );
              })}
            </tr>
          ))}
          <tr><td />{impact.map((name) => <th key={name} scope="col" className="pt-1 font-medium text-stone-600">{t(name)}</th>)}</tr>
        </tbody>
      </table>
      <p className="mt-1 text-xs text-stone-500">{t('Rows: likelihood. Columns: impact. Score = likelihood × impact.')}</p>
    </div>
  );
}
