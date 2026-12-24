import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { api, setCsrf } from '../api/client';
import { t } from '../i18n';
import { Button, Card, Form, useAction, useGet, useProduct } from '../ui';

export function Brand({ light = false }: { light?: boolean }) {
  const product = useProduct();
  return (
    <span className={`inline-flex items-center gap-2 text-lg font-semibold ${light ? 'text-white' : 'text-teal-950'}`}>
      <img src="/brand/badge.svg" alt="" className="size-10" />
      {product}
    </span>
  );
}

export function Landing() {
  const product = useProduct();
  const academy: string | undefined = useGet('/api/config').data?.academy_url;
  return (
    <main className="mx-auto grid min-h-screen max-w-3xl content-center gap-8 px-6 text-center">
      <div>
        <img src="/brand/horizontal.png" alt={product} className="mx-auto w-full max-w-xl" />
        <h1 className="mt-6 text-3xl font-semibold text-stone-900 sm:text-4xl">
          {t('Track your security controls, risks and evidence in one place.')}
        </h1>
      </div>
      <ul className="grid gap-4 text-left sm:grid-cols-3">
        {[[t('See your posture'), t('Know which controls are met, deficient or not yet assessed.')],
          [t('Keep the proof'), t('Attach evidence to each control and keep its history.')],
          [t('Plan the fixes'), t('Turn gaps into tasks, owners and due dates.')]].map(([title, text]) => (
          <li key={title} className="rounded-xl border border-stone-200 bg-white p-4">
            <h2 className="font-semibold text-teal-900">{title}</h2>
            <p className="mt-1 text-sm text-stone-600">{text}</p>
          </li>
        ))}
      </ul>
      <div className="flex flex-wrap justify-center gap-3">
        <Link to="/app" className="rounded-md bg-teal-800 px-5 py-2.5 font-medium text-white hover:bg-teal-700">{t('Falcon Application')}</Link>
        {academy && <a href={academy} className="rounded-md border border-teal-800 px-5 py-2.5 font-medium text-teal-900">{t('{product} Academy', { product })}</a>}
        <Link to="/product" className="px-3 py-2.5 font-medium text-teal-900 underline">{t('See the product')}</Link>
      </div>
    </main>
  );
}

const USE_CASES = () => [
  ['authorize', t('Authorize a new IT system'), t('Scope it, select controls, assess, collect evidence, review and produce a report ready for signature.')],
  ['supplier', t('Prepare a supplier assessment'), t('Find the gaps, plan the remediation and export a System Security Plan.')],
  ['migrate', t('Move to another framework'), t('Reuse assessments and evidence through mappings you import, and list what is left.')],
  ['risk', t('Manage risk'), t('Register risks, treat them with action plans and follow the trend.')],
  ['shared', t('Reuse shared controls and policies'), t('Assess a shared service or policy once and apply it to many systems.')],
];

export function Product() {
  const [missing, setMissing] = useState<string[]>([]);
  const config = useGet('/api/config');
  const product = useProduct();
  return (
    <main className="mx-auto max-w-4xl px-6 py-10">
      <Link to="/"><Brand /></Link>
      <h1 className="mt-8 text-3xl font-semibold text-stone-900">{t('A working record of your compliance')}</h1>
      <p className="mt-3 max-w-2xl text-stone-600">
        {t('{product} holds your frameworks, systems, assessments, evidence, risks and action plans. AI can draft text for you; a person always decides.', { product })}
      </p>
      <div className="mt-5 flex gap-3">
        <Link to="/app" className="rounded-md bg-teal-800 px-4 py-2 font-medium text-white">{t('Sign in')}</Link>
        {config.data?.demo_mode && <Link to="/app?demo=1" className="rounded-md border border-teal-800 px-4 py-2 font-medium text-teal-900">{t('Try the demo')}</Link>}
      </div>
      <div className="mt-10 grid gap-8">
        {USE_CASES().map(([key, title, text]) => (
          <section key={key}>
            <h2 className="text-xl font-semibold text-teal-950">{title}</h2>
            <p className="mt-1 text-stone-600">{text}</p>
            {!missing.includes(key) && <img src={`/screenshots/${key}.png`} alt={title} loading="lazy"
              onError={() => setMissing((m) => [...m, key])} className="mt-3 w-full rounded-xl border border-stone-200 shadow-sm" />}
          </section>
        ))}
      </div>
    </main>
  );
}

export function SignIn({ step }: { step: 'password' | 'code' }) {
  const demo = new URLSearchParams(location.search).has('demo');
  const [stage, setStage] = useState<'password' | 'code' | 'signup'>(step);
  const navigate = useNavigate();
  const config = useGet('/api/config');
  const finish = () => navigate('/app', { replace: true });
  const login = useAction((v: any) => api('POST', '/api/auth/login', { body: v }), (r) => {
    setCsrf(r.csrf_token);
    if (r.mfa_required) setStage('code'); else finish();
  });
  const verify = useAction((v: any) => api('POST', '/api/auth/mfa/verify', { body: v }), (r) => { setCsrf(r.csrf_token); finish(); });
  const signup = useAction((v: any) => api('POST', '/api/auth/signup', { body: v }), (r) => { setCsrf(r.csrf_token); finish(); });
  return (
    <main className="mx-auto mt-16 max-w-md px-4">
      <div className="mb-4 text-center"><Link to="/"><Brand /></Link></div>
      <Card title={stage === 'signup' ? t('Create your organization') : stage === 'code' ? t('Enter your authentication code') : t('Sign in')}>
        {demo && config.data?.demo_mode && stage === 'password' && (
          <p className="mb-3 rounded-md bg-amber-50 p-3 text-sm text-amber-900">
            {t('Demo accounts (fictional data):')} admin@northwind.example, manager@…, owner@…, auditor@… — {t('password')} <code>Demo-Falcon-2026!</code>
          </p>
        )}
        {stage === 'password' && (
          <Form key="p" submit={t('Sign in')} pending={login.isPending} error={login.error} onSubmit={(v) => login.mutate(v)}
            initial={demo ? { email: 'admin@northwind.example', password: 'Demo-Falcon-2026!' } : {}}
            fields={[{ name: 'email', label: t('Email'), type: 'email', required: true, wide: true },
              { name: 'password', label: t('Password'), type: 'password', required: true, wide: true }]} />
        )}
        {stage === 'code' && (
          <Form key="c" submit={t('Verify')} pending={verify.isPending} error={verify.error} onSubmit={(v) => verify.mutate(v)}
            fields={[{ name: 'code', label: t('6-digit code'), required: true, wide: true }]} />
        )}
        {stage === 'signup' && (
          <Form key="s" submit={t('Create')} pending={signup.isPending} error={signup.error} onSubmit={(v) => signup.mutate(v)}
            fields={[{ name: 'organization', label: t('Organization name'), required: true, wide: true },
              { name: 'name', label: t('Your name'), required: true, wide: true },
              { name: 'email', label: t('Email'), type: 'email', required: true, wide: true },
              { name: 'password', label: t('Password (12 characters or more)'), type: 'password', required: true, wide: true }]} />
        )}
        {config.data?.signup_open && stage !== 'code' && (
          <Button kind="ghost" className="mt-3" onClick={() => setStage(stage === 'signup' ? 'password' : 'signup')}>
            {stage === 'signup' ? t('I already have an account') : t('Create an organization')}
          </Button>
        )}
      </Card>
    </main>
  );
}
