// English source strings are the keys; fr.json holds the French. i18n.test.ts fails on a missing entry.
import fr from './fr.json';

export type Language = 'en' | 'fr';
let language: Language = (localStorage.getItem('language') as Language) || 'en';

export const getLanguage = () => language;
export function setLanguage(next: Language) {
  if (next === language) return;
  localStorage.setItem('language', next);
  location.reload();
}
export function adoptLanguage(next: Language) {
  language = next;
  localStorage.setItem('language', next);
  document.documentElement.lang = next;
}

export function t(text: string, values: Record<string, string | number> = {}): string {
  let out = language === 'fr' ? (fr as Record<string, string>)[text] ?? text : text;
  for (const [key, value] of Object.entries(values)) out = out.replace(`{${key}}`, String(value));
  return out;
}
