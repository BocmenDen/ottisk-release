import { effect } from '@preact/signals';
import type { Language } from '../api/types';
import { ru, type Dict, type Entry, type Key } from './ru';
import { en } from './en';
import { lang, locale } from './plural';

export { lang, locale, plural } from './plural';
export type { Key } from './ru';

const dicts = (): Record<Language, Dict> => ({ ru, en });

type Params = Record<string, string | number>;

export function t(key: Key, p: Params = {}): string {
  const e: Entry = dicts()[lang.value][key] ?? ru[key];
  const s = typeof e === 'function' ? e(p) : e;
  return s.replace(/\{(\w+)\}/g, (m, k) => (k in p ? String(p[k]) : m));
}

export const num = (n: number, digits = 0) => new Intl.NumberFormat(locale(), { maximumFractionDigits: digits, minimumFractionDigits: digits }).format(n);

export function fmtDist(m: number): string {
  const en = lang.value === 'en';
  return m < 1000 ? `${Math.max(10, Math.round(m / 10) * 10)} ${en ? 'm' : 'м'}` : `${num(m / 1000, 1)} ${en ? 'km' : 'км'}`;
}

export function fmtMin(n: number): string {
  const [h, mi] = lang.value === 'en' ? ['h', 'min'] : ['ч', 'мин'];
  return n < 60 ? `${n} ${mi}` : n % 60 ? `${Math.floor(n / 60)} ${h} ${n % 60} ${mi}` : `${n / 60} ${h}`;
}

export const fmtDate = (ts: number, o: Intl.DateTimeFormatOptions) => new Intl.DateTimeFormat(locale(), o).format(ts);

export function initialLanguage(): Language {
  return (navigator.language || '').toLowerCase().startsWith('en') ? 'en' : 'ru';
}

export function initI18n(): void {
  effect(() => {
    document.documentElement.lang = lang.value;
    document.title = t('app.title');
  });
}
