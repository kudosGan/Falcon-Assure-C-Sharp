import { useEffect, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { Link, NavLink, Route, Routes, useNavigate } from 'react-router-dom';
import { api, ApiError, setCsrf } from './api/client';
import { SiteFooter } from './chrome';
import { adoptLanguage, getLanguage, t } from './i18n';
import { Platform, Settings, UserPage, Users } from './pages/admin';
import { Assistant, Reports } from './pages/assistant';
import { ControlPage } from './pages/control';
import { Frameworks, Policies } from './pages/library';
import { PlanPage, Plans } from './pages/plans';
import { Brand, Landing, Product, SignIn } from './pages/public';
import { Readiness } from './pages/readiness';
import { Risks } from './pages/risks';
import { Dashboard, SystemPage, Systems } from './pages/systems';
import { Session, useSession, type Me } from './session';
import { Button, useAction, useGet, useProduct } from './ui';

export default function App() {
  const product = useProduct();
  useEffect(() => { if (product) document.title = product; }, [product]);
  return (
    <Routes>
      <Route path="/" element={<Landing />} />
      <Route path="/product" element={<Product />} />
      <Route path="/app/*" element={<Gate />} />
      <Route path="*" element={<Landing />} />
    </Routes>
  );
}

/** Shows sign-in until there is a session. */
function Gate() {
  const q = useGet<Me>('/api/me');
  if (q.isLoading) return <p className="p-8 text-stone-500">{t('Loading…')}</p>;
  if (q.error || !q.data) {
    const needsCode = q.error instanceof ApiError && q.error.message.includes('authentication code');
    return <SignIn step={needsCode ? 'code' : 'password'} />;
  }
  const me = q.data;
  setCsrf(me.csrf_token);
  if (me.language !== getLanguage()) adoptLanguage(me.language);
  return <Session.Provider value={me}><Shell /></Session.Provider>;
}

function Shell() {
  const { me, can } = useSession();
  const navigate = useNavigate();
  const client = useQueryClient();
  const product = useProduct();
  const academy: string | undefined = useGet('/api/config').data?.academy_url;
  const signOut = async () => {
    await api('POST', '/api/auth/logout');
    client.clear();
    navigate('/product');
  };
  const links = me.is_platform_admin
    ? [['/app', t('Organizations'), true], ['/app/settings', t('Settings'), true]] as const
    : [
      ['/app', t('Dashboard'), can('systems')], ['/app/systems', t('Systems'), can('systems')],
      ['/app/frameworks', t('Frameworks'), can('frameworks')], ['/app/readiness', t('CPCSC readiness'), can('assessments')],
      ['/app/policies', t('Policies'), can('policies')],
      ['/app/risks', t('Risk'), can('risks')], ['/app/plans', t('Action plans'), can('plans')],
      ['/app/assistant', t('Assistant'), can('ai')], ['/app/reports', t('Reports'), can('reports')],
      ['/app/users', t('Users'), can('users')], ['/app/settings', t('Settings'), true],
    ] as const;
  return (
    <div className="min-h-screen md:flex">
      <nav className="bg-teal-950 p-4 text-teal-50 md:w-56 md:shrink-0">
        <Brand light />
        <p className="mt-1 text-xs text-teal-300">{me.organization?.name ?? t('Platform administration')}</p>
        <ul className="mt-4 flex flex-wrap gap-1 md:block">
          {links.filter((l) => l[2]).map(([to, name]) => (
            <li key={to}><NavLink to={to} end={to === '/app'}
              className={({ isActive }) => `block rounded-md px-3 py-1.5 text-sm ${isActive ? 'bg-teal-800 font-semibold text-white' : 'text-teal-100 hover:bg-teal-900'}`}>{name}</NavLink></li>
          ))}
        </ul>
        {academy && <a href={academy} target="_blank" rel="noreferrer" className="mt-2 block rounded-md px-3 py-1.5 text-sm text-teal-100 hover:bg-teal-900">{t('{product} Academy', { product })} ↗</a>}
        <p className="mt-6 text-xs text-teal-300">{me.name}</p>
        <button type="button" className="text-sm underline" onClick={signOut}>{t('Sign out')}</button>
      </nav>
      <div className="min-w-0 flex-1">
        {me.organization?.is_demo && <p className="bg-amber-300 px-4 py-1 text-center text-xs font-semibold text-teal-950">{t('Demo data — fictional organization')}</p>}
        {me.organization && <Notifications />}
        <main className="mx-auto max-w-6xl p-4 md:p-6">
          {me.mfa_setup_required && <p className="mb-4 rounded-md bg-amber-100 p-3 text-sm">{t('Your role requires multi-factor authentication. Set it up to continue.')}</p>}
          {me.must_reset && <p className="mb-4 rounded-md bg-amber-100 p-3 text-sm">{t('Please change your password in Settings.')}</p>}
          {me.mfa_setup_required || me.must_reset ? <Settings /> : me.is_platform_admin ? (
            <Routes><Route path="settings" element={<Settings />} /><Route path="*" element={<Platform />} /></Routes>
          ) : (
            <Routes>
              <Route index element={<Dashboard />} />
              <Route path="systems" element={<Systems />} />
              <Route path="systems/:id" element={<SystemPage />} />
              <Route path="assessments/:id" element={<ControlPage />} />
              <Route path="frameworks" element={<Frameworks />} />
              <Route path="readiness" element={<Readiness />} />
              <Route path="policies" element={<Policies />} />
              <Route path="risks" element={<Risks />} />
              <Route path="plans" element={<Plans />} />
              <Route path="plans/:id" element={<PlanPage />} />
              <Route path="assistant" element={<Assistant />} />
              <Route path="reports" element={<Reports />} />
              <Route path="users" element={<Users />} />
              <Route path="users/:id" element={<UserPage />} />
              <Route path="settings" element={<Settings />} />
              <Route path="*" element={<p>{t('Page not found.')} <Link className="underline" to="/app">{t('Dashboard')}</Link></p>} />
            </Routes>
          )}
        </main>
        <SiteFooter />
      </div>
    </div>
  );
}

function Notifications() {
  const q = useGet<any[]>('/api/notifications');
  const [open, setOpen] = useState(false);
  const read = useAction(() => api('POST', '/api/notifications/read'));
  const unread = q.data?.filter((n) => !n.is_read).length ?? 0;
  return (
    <div className="flex justify-end px-4 pt-3">
      <div className="relative">
        <Button kind="ghost" aria-expanded={open} onClick={() => { setOpen(!open); if (!open && unread) read.mutate(); }}>
          {t('Notifications')}{unread > 0 && <span className="ml-1 rounded-full bg-red-700 px-1.5 text-xs text-white">{unread}</span>}
        </Button>
        {open && (
          <ul className="absolute right-0 z-10 mt-1 max-h-80 w-80 overflow-auto rounded-lg border border-stone-200 bg-white p-2 text-sm shadow-lg">
            {q.data?.map((n) => <li key={n.id} className="border-b border-stone-100 py-1.5"><Link to={n.link || '/app'} onClick={() => setOpen(false)}>{n.message}</Link></li>)}
            {!q.data?.length && <li className="p-2 text-stone-500">{t('No notifications.')}</li>}
          </ul>
        )}
      </div>
    </div>
  );
}
