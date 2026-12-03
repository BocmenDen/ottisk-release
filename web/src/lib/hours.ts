import type { Hours, Weekday } from '../api/types';
import { t } from '../i18n';

export const DAY_OF_WEEK: Weekday[] = ['sun', 'mon', 'tue', 'wed', 'thu', 'fri', 'sat'];

const minutes = (time: string) => { const [h, m] = time.split(':').map(Number); return h * 60 + (m || 0); };

export interface OpenNow { state: 'open' | 'closed' | 'unknown'; text: string }

export function openNow(h: Hours | null | undefined, now = new Date()): OpenNow {
  if (!h?.week) return { state: 'unknown', text: '' };
  const day = DAY_OF_WEEK[now.getDay()];
  const prev = DAY_OF_WEEK[(now.getDay() + 6) % 7];
  const tm = now.getHours() * 60 + now.getMinutes();

  for (const r of h.week[prev] ?? []) if (minutes(r.close) < minutes(r.open) && tm < minutes(r.close)) return { state: 'open', text: t('hours.open', { t: r.close }) };
  const today = h.week[day];
  if (today === null) return { state: 'unknown', text: t('hours.noData') };
  if (today.length === 0) return { state: 'closed', text: t('hours.dayOff') };
  for (const r of today) {
    const o = minutes(r.open), c = minutes(r.close);
    const open = c > o ? tm >= o && tm < c : tm >= o;
    if (open) return { state: 'open', text: r.open === '00:00' && r.close === '24:00' ? t('hours.allDay') : t('hours.open', { t: r.close }) };
  }
  const next = today.find((r) => minutes(r.open) > tm);
  return { state: 'closed', text: next ? t('hours.opensAt', { t: next.open }) : t('hours.closed') };
}
