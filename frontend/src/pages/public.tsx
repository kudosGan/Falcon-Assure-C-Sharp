import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { api, setCsrf } from '../api/client';
import { SitePage } from '../chrome';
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
    <SitePage>
    <main className="text-center">
      <section className="bg-gradient-to-b from-white to-transparent px-6 pt-6 pb-8">
        <img src="/brand/horizontal.png" alt={product} className="mx-auto w-full max-w-md" />
        <h1 className="mx-auto mt-4 max-w-2xl text-3xl font-semibold text-teal-950">
          {t('Track your security controls, risks and evidence in one place.')}
        </h1>
        <div className="mt-6 flex flex-wrap justify-center gap-3">
          <Link to="/app" className="rounded-full bg-teal-800 px-6 py-2.5 font-medium text-white hover:bg-teal-700">{t('Falcon Application')}</Link>
          {academy && <a href={academy} className="rounded-full border border-stone-200 bg-white px-6 py-2.5 font-medium text-teal-800">{t('{product} Academy', { product })}</a>}
          <Link to="/product" className="rounded-full border border-stone-200 bg-white px-6 py-2.5 font-medium text-teal-800">{t('See the product')}</Link>
        </div>
      </section>
      <ul className="mx-auto grid max-w-5xl gap-3 border-t border-stone-200 px-6 py-8 text-left sm:grid-cols-3">
        {[[t('See your posture'), t('Know which controls are met, deficient or not yet assessed.')],
          [t('Keep the proof'), t('Attach evidence to each control and keep its history.')],
          [t('Plan the fixes'), t('Turn gaps into tasks, owners and due dates.')]].map(([title, text]) => (
          <li key={title} className="rounded-lg border border-t-3 border-stone-200 border-t-teal-300 bg-white p-4">
            <h2 className="font-semibold text-teal-900">{title}</h2>
            <p className="mt-1 text-sm text-stone-600">{text}</p>
          </li>
        ))}
      </ul>
    </main>
    </SitePage>
  );
}

const USE_CASES = () => [
  ['authorize', t('Authorize a new IT system'), t('Scope it, select controls, assess, collect evidence, review and produce a report ready for signature.'), '/app/systems'],
  ['supplier', t('Prepare a supplier assessment'), t('Find the gaps, plan the remediation and export a System Security Plan.'), '/app/systems'],
  ['migrate', t('Move to another framework'), t('Reuse assessments and evidence through mappings you import, and list what is left.'), '/app/frameworks'],
  ['risk', t('Manage risk'), t('Register risks, treat them with action plans and follow the trend.'), '/app/risks'],
  ['shared', t('Reuse shared controls and policies'), t('Assess a shared service or policy once and apply it to many systems.'), '/app/policies'],
];

export function Product() {
  const [missing, setMissing] = useState<string[]>([]);
  const config = useGet('/api/config');
  const product = useProduct();
  return (
    <SitePage>
    <main className="mx-auto max-w-4xl px-6 py-10">
      <h1 className="text-3xl font-semibold text-stone-900">{t('A working record of your compliance')}</h1>
      <p className="mt-3 max-w-2xl text-stone-600">
        {t('{product} holds your frameworks, systems, assessments, evidence, risks and action plans. AI can draft text for you; a person always decides.', { product })}
      </p>
      <div className="mt-5 flex gap-3">
        <Link to="/app" className="rounded-md bg-teal-800 px-4 py-2 font-medium text-white">{t('Sign in')}</Link>
        {config.data?.demo_mode && <Link to="/app?demo=1" className="rounded-md border border-teal-800 px-4 py-2 font-medium text-teal-900">{t('Try the demo')}</Link>}
      </div>
      <div className="mt-10 grid gap-8">
        {USE_CASES().map(([key, title, text, screen]) => (
          <section key={key}>
            <h2 className="text-xl font-semibold text-teal-950">{title}</h2>
            <p className="mt-1 text-stone-600">{text}</p>
            <Link to={config.data?.demo_mode ? `${screen}?demo=1` : screen} aria-label={`${t('Open in the application')}: ${title}`}
              className="mt-2 inline-block rounded-md border border-teal-800 px-3 py-1.5 text-sm font-medium text-teal-900 hover:bg-teal-50">
              {t('Open in the application')}
            </Link>
            {!missing.includes(key) && <img src={`/screenshots/${key}.png`} alt={title} loading="lazy"
              onError={() => setMissing((m) => [...m, key])} className="mt-3 w-full rounded-xl border border-stone-200 shadow-sm" />}
          </section>
        ))}
      </div>
    </main>
    </SitePage>
  );
}

export function SignIn({ step }: { step: 'password' | 'code' }) {
  const demo = new URLSearchParams(location.search).has('demo');
  const [stage, setStage] = useState<'password' | 'code' | 'signup'>(step);
  const navigate = useNavigate();
  const config = useGet('/api/config');
  // Stay on the screen that was asked for, so links to it still work after signing in.
  const finish = () => navigate(location.pathname.startsWith('/app') ? location.pathname : '/app', { replace: true });
  const login = useAction((v: any) => api('POST', '/api/auth/login', { body: v }), (r) => {
    setCsrf(r.csrf_token);
    if (r.mfa_required) setStage('code'); else finish();
  });
  const verify = useAction((v: any) => api('POST', '/api/auth/mfa/verify', { body: v }), (r) => { setCsrf(r.csrf_token); finish(); });
  const signup = useAction((v: any) => api('POST', '/api/auth/signup', { body: v }), (r) => { setCsrf(r.csrf_token); finish(); });
  return (
    <SitePage>
    <main className="mx-auto mt-12 mb-8 max-w-md px-4">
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
    </SitePage>
  );
}
