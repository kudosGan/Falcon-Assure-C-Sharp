// Public header and the footer shared by every page.
import type { ReactNode } from 'react';
import { Link, NavLink } from 'react-router-dom';
import { t } from './i18n';
import { useGet, useProduct } from './ui';

const nav = ({ isActive }: { isActive: boolean }) =>
  `px-3 py-3 text-[15px] ${isActive ? 'text-teal-800 shadow-[inset_0_-2px_0_var(--color-teal-300)]' : 'text-teal-950 hover:text-teal-800'}`;

export function SiteHeader() {
  const product = useProduct();
  const tutorial: string | undefined = useGet('/api/config').data?.academy_url;
  return (
    <header className="sticky top-0 z-20 flex flex-wrap items-center gap-x-6 gap-y-1 border-b-2 border-teal-300 bg-white px-6 py-1.5">
      <Link to="/" className="inline-flex items-center gap-2 text-teal-950">
        <img src="/brand/badge.svg" alt="" className="size-10" />
        <span className="text-lg leading-tight font-bold">
          {product}
          <small className="block text-[11px] font-normal text-teal-800">{t('Govern. Risk. Comply.')}</small>
        </span>
      </Link>
      <nav aria-label={t('Main')} className="flex flex-1 justify-center gap-1">
        <NavLink to="/" end className={nav}>{t('Home')}</NavLink>
        <NavLink to="/product" className={nav}>{t('Product')}</NavLink>
        {tutorial && <a href={tutorial} className={nav({ isActive: false })}>{t('Tutorial')}</a>}
      </nav>
      <Link to="/app" className="rounded-full border border-teal-300 px-6 py-1.5 font-semibold text-teal-950 hover:bg-teal-950 hover:text-white">
        {t('Login')}
      </Link>
    </header>
  );
}

export function SiteFooter() {
  const product = useProduct();
  return (
    <footer className="border-t border-stone-200 bg-white px-4 py-3 text-center text-[13px] text-stone-500 print:hidden">
      {t('{product} is registered and is part of MurphyGAN.', { product })} © {new Date().getFullYear()} MurphyGAN. {t('All rights reserved.')}
    </footer>
  );
}

/** Header, page and a footer that stays at the bottom of short pages. */
export function SitePage({ children }: { children: ReactNode }) {
  return (
    <div className="flex min-h-screen flex-col">
      <SiteHeader />
      <div className="flex-1">{children}</div>
      <SiteFooter />
    </div>
  );
}
