import { useState } from 'preact/hooks';
import type { Hours, Mark, Photo, TimeRange, Weekday } from '../api/types';
import { t } from '../i18n';
import { openViewer } from './Viewer';
import { PhotoMarks } from './PhotoMarks';
import { marksOf } from '../state/detail';
import { DAY_OF_WEEK, openNow } from '../lib/hours';
import { chunk, stripCites } from '../lib/text';

export function Rich({ text, class: cls }: { text: string | null | undefined; class?: string }) {
  if (!text) return null;
  const paras = stripCites(text).split(/\n+/).map((p) => p.trim()).filter(Boolean).flatMap(chunk);
  return <>{paras.map((p, i) => <p key={i} class={cls}>{p}</p>)}</>;
}

export function label(t: string | null | undefined): string | null {
  const v = t?.trim();
  return !v || /^[a-z][A-Za-z0-9]*(?:_[A-Za-z0-9]+)*$/.test(v) ? null : v;
}

export function MarkTag({ mark }: { mark: Mark | null | undefined }) {
  if (mark === 'tradition') return <span class="mark tradition">{t('story.tradition')}</span>;
  if (mark === 'hypothesis') return <span class="mark hypothesis">{t('story.hypothesis')}</span>;
  return null;
}

const isWebPhoto = (p: Photo) => !p.license && !!p.page;

export function credit(p: Photo): string {

  const author = p.author?.replace(/Wikidata P\d+\s*\/\s*/g, '').replace(/\s*\(категория объекта\)/g, '').trim();
  const by = isWebPhoto(p) && author ? t('photo.by', { a: author }) : author;
  return [p.year ? String(p.year) : null, by, p.license?.replace(/ /g, '\u00A0')].filter(Boolean).join(' · ');
}

export function PhotoView({ photo, class: cls = '', caption = true, marked, active }: { photo: Photo; class?: string; caption?: boolean; marked?: boolean; active?: string | null }) {
  const [broken, setBroken] = useState(false);
  const [img, setImg] = useState<HTMLImageElement | null>(null);
  const marks = marked ? marksOf(photo) : [];
  if (broken) return null;

  const ratio = photo.width && photo.height ? Math.max(photo.width / photo.height, 0.8) : null;
  return (
    <figure class={`photo-fig ${cls}${marks.length ? ' marked' : ''}`} data-photo={photo.url} style={ratio ? { '--ratio': ratio.toFixed(4) } : undefined}>
      <button type="button" class="shot" aria-label={t('viewer.open')} onClick={() => openViewer([photo])}>
        { }
        <img ref={setImg} src={photo.thumb ?? photo.url} alt={photo.caption ?? ''} width={photo.width ?? undefined} height={photo.height ?? undefined}
          loading="lazy" decoding="async" onError={() => setBroken(true)} />
        {marks.length > 0 && img && <PhotoMarks img={img} marks={marks} active={active} />}
      </button>
      { }
      {caption && (photo.caption || !photo.verified) && (
        <figcaption>
          {photo.caption}
          {!photo.verified && <span class="mark hypothesis">{t('story.probably')}</span>}
        </figcaption>
      )}
    </figure>
  );
}

const ORDER: Weekday[] = ['mon', 'tue', 'wed', 'thu', 'fri', 'sat', 'sun'];

const fmtRanges = (r: TimeRange[] | null) => (r === null ? '—' : r.length === 0 ? t('hours.off') : r.map((x) => `${x.open}–${x.close}`).join(', '));

export function HoursView({ hours }: { hours: Hours }) {
  const now = openNow(hours);
  const today = DAY_OF_WEEK[new Date().getDay()];
  return (
    <section class="hours">
      <h3 class="h3">{t('hours.title')}</h3>
      {now.state !== 'unknown' && <p class={`open-now ${now.state}`}>{t('hours.todayIs', { d: t(`day.${today}`) })} · {now.text}</p>}
      {hours.week ? (
        <dl class="week">
          {ORDER.map((d) => (
            <div key={d} class={d === today ? 'today' : ''}><dt>{t(`day.${d}`)}</dt><dd>{fmtRanges(hours.week![d])}</dd></div>
          ))}
        </dl>
      ) : <p>{hours.text}</p>}
      {hours.exceptions.length > 0 && <p class="ink-2 small">{hours.exceptions.join('; ')}</p>}
      <p class="muted small">
        {hours.source === 'web' ? t('hours.web') : t('hours.osm')}
        {hours.checkedAt && t('hours.checked', { d: hours.checkedAt })}
        {hours.url && <> · <a href={hours.url} target="_blank" rel="noopener">{t('hours.source')}</a></>}
      </p>
    </section>
  );
}

export const stars = (level: number) => '★'.repeat(Math.max(1, Math.min(3, level)));
