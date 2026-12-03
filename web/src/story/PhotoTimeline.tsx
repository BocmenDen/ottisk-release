import { useEffect, useRef, useState } from 'preact/hooks';
import type { Photo, TimelinePhoto } from '../api/types';
import { t } from '../i18n';
import { Icon } from '../ui/Icons';
import { dash } from '../lib/text';
import { openViewer } from './Viewer';

const src = (p: Photo) => p.thumb ?? p.url;

export function PhotoTimeline({ title, items, big = false }: { title: string | null; items: TimelinePhoto[]; big?: boolean }) {
  const [bad, setBad] = useState<string[]>([]);
  const list = items.filter((x) => x.photo && !bad.includes(x.photo.url));
  const [at, setAt] = useState(0);
  const scale = useRef<HTMLDivElement>(null);
  const swipe = useRef<{ x: number; y: number } | null>(null);
  const swiped = useRef(false);

  const i = Math.min(at, Math.max(0, list.length - 1));
  const cur = list[i];

  useEffect(() => {
    const box = scale.current, el = box?.querySelector<HTMLElement>('[aria-selected="true"]');
    if (box && el) box.scrollTo({ left: el.offsetLeft - (box.clientWidth - el.offsetWidth) / 2, behavior: 'smooth' });
  }, [i]);

  if (!cur) return null;

  const go = (n: number) => setAt(Math.max(0, Math.min(list.length - 1, n)));
  const caption = (x: TimelinePhoto) => x.caption || x.photo.caption || '';
  const open = () => openViewer(list.map((x) => ({ ...x.photo, year: null, caption: [dash(x.year), caption(x)].filter(Boolean).join(' · ') })), i);
  const drop = () => setBad((b) => (b.includes(cur.photo.url) ? b : [...b, cur.photo.url]));

  const onDown = (e: PointerEvent) => { swipe.current = { x: e.clientX, y: e.clientY }; swiped.current = false; };
  const onUp = (e: PointerEvent) => {
    const s = swipe.current; swipe.current = null;
    if (!s) return;
    const dx = e.clientX - s.x, dy = e.clientY - s.y;
    if (Math.abs(dx) > 45 && Math.abs(dx) > Math.abs(dy)) { swiped.current = true; go(dx < 0 ? i + 1 : i - 1); }
  };
  const onKey = (e: KeyboardEvent) => {
    if (e.key === 'ArrowLeft') { e.preventDefault(); go(i - 1); } else if (e.key === 'ArrowRight') { e.preventDefault(); go(i + 1); }
  };

  return (
    <section class={`ptl${big ? ' big' : ''}`} onKeyDown={onKey}>
      {title && <h3 class="h3">{title}</h3>}

      <div class="ptl-scale" ref={scale} role="tablist" aria-label={title ?? t('ptl.label')}>
        <div class="ptl-line">
          {list.map((x, k) => (
            <button key={x.photo.url} type="button" role="tab" aria-selected={k === i} class={k === list.length - 1 ? 'is-now' : ''} onClick={() => go(k)}>
              <span class="ptl-year">{dash(x.year)}</span>
              <i />
            </button>
          ))}
        </div>
      </div>

      <div class="ptl-head">
        <button type="button" class="ib outlined prev" aria-label={t('ptl.prev')} disabled={i === 0} onClick={() => go(i - 1)}><Icon name="chev" /></button>
        <b class="ptl-big" aria-live="polite">{dash(cur.year)}</b>
        <button type="button" class="ib outlined" aria-label={t('ptl.next')} disabled={i === list.length - 1} onClick={() => go(i + 1)}><Icon name="chev" /></button>
      </div>

      <button type="button" class="ptl-stage" aria-label={t('viewer.open')} onPointerDown={onDown} onPointerUp={onUp} onPointerCancel={() => { swipe.current = null; }}
        onClick={() => { if (swiped.current) { swiped.current = false; return; } open(); }}>
        <img key={cur.photo.url} src={src(cur.photo)} alt={caption(cur)} loading="lazy" decoding="async" draggable={false} onError={drop} />
      </button>

      <p class="ptl-cap">
        {caption(cur)}
        {cur.photo.verified === false && <span class="mark hypothesis">{t('story.probably')}</span>}
      </p>
    </section>
  );
}
