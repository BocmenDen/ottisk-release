import { signal } from '@preact/signals';
import { useEffect, useRef, useState } from 'preact/hooks';
import type { Photo } from '../api/types';
import { Icon } from '../ui/Icons';
import { t } from '../i18n';
import { credit } from './bits';

interface Open { photos: Photo[]; index: number }
const current = signal<Open | null>(null);
let pushed = false;

export function openViewer(photos: Photo[], index = 0): void {
  if (!photos.length) return;
  current.value = { photos, index: Math.max(0, Math.min(index, photos.length - 1)) };
  try { history.pushState({ ...(history.state ?? {}), viewer: true }, '', location.href); pushed = true; } catch { pushed = false; }
}

function closeViewer(): void {
  if (!current.value) return;
  current.value = null;
  if (pushed) { pushed = false; history.back(); }
}

if (typeof window !== 'undefined') {
  window.addEventListener('popstate', () => { if (current.value) { pushed = false; current.value = null; } });
}

const clamp = (v: number, a: number, b: number) => Math.max(a, Math.min(b, v));

export function PhotoViewer() {
  const cur = current.value;
  if (!cur) return null;
  return <Stage key={cur.photos[0].url} {...cur} />;
}

function Stage({ photos, index: start }: Open) {
  const [i, setI] = useState(start);
  const [z, setZ] = useState({ s: 1, x: 0, y: 0 });
  const [drag, setDrag] = useState(0);
  const [loaded, setLoaded] = useState(false);
  const [broken, setBroken] = useState(false);
  const box = useRef<HTMLDivElement>(null);
  const ptr = useRef(new Map<number, { x: number; y: number }>());
  const gest = useRef({ d0: 0, s0: 1, x0: 0, y0: 0, sx: 0, sy: 0, moved: false, t: 0 });
  const p = photos[i];
  const many = photos.length > 1;

  const go = (n: number) => { if (n < 0 || n >= photos.length) { setDrag(0); return; } setI(n); setZ({ s: 1, x: 0, y: 0 }); setDrag(0); setLoaded(false); setBroken(false); };

  useEffect(() => {
    const k = (e: KeyboardEvent) => {
      if (e.key === 'Escape') closeViewer();
      else if (e.key === 'ArrowRight') go(i + 1);
      else if (e.key === 'ArrowLeft') go(i - 1);
    };
    window.addEventListener('keydown', k);
    const prev = document.body.style.overflow; document.body.style.overflow = 'hidden';
    return () => { window.removeEventListener('keydown', k); document.body.style.overflow = prev; };
  });

  const dist = () => { const [a, b] = [...ptr.current.values()]; return Math.hypot(a.x - b.x, a.y - b.y); };
  const onDown = (e: PointerEvent) => {
    try { (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId); } catch {   }
    ptr.current.set(e.pointerId, { x: e.clientX, y: e.clientY });
    const g = gest.current;
    if (ptr.current.size === 2) { g.d0 = dist(); g.s0 = z.s; }
    else { g.sx = e.clientX; g.sy = e.clientY; g.x0 = z.x; g.y0 = z.y; g.moved = false; }
  };
  const onMove = (e: PointerEvent) => {
    if (!ptr.current.has(e.pointerId)) return;
    ptr.current.set(e.pointerId, { x: e.clientX, y: e.clientY });
    const g = gest.current;
    if (ptr.current.size >= 2) {
      const s = clamp(g.s0 * dist() / (g.d0 || 1), 1, 5);
      setZ((o) => (s === 1 ? { s, x: 0, y: 0 } : { ...o, s }));
      g.moved = true; return;
    }
    const dx = e.clientX - g.sx, dy = e.clientY - g.sy;
    if (Math.abs(dx) + Math.abs(dy) > 6) g.moved = true;
    if (z.s > 1) {
      const w = (box.current?.clientWidth ?? 0) * (z.s - 1) / 2, h = (box.current?.clientHeight ?? 0) * (z.s - 1) / 2;
      setZ({ s: z.s, x: clamp(g.x0 + dx, -w, w), y: clamp(g.y0 + dy, -h, h) });
    } else if (many) setDrag(dx);
  };
  const onUp = (e: PointerEvent) => {
    const had = ptr.current.delete(e.pointerId);
    const g = gest.current;
    if (!had || ptr.current.size > 0) return;
    if (z.s === 1 && many && Math.abs(drag) > 60) { go(drag < 0 ? i + 1 : i - 1); return; }
    setDrag(0);
    if (!g.moved) {
      const now = Date.now();
      if (now - g.t < 300) setZ(z.s > 1 ? { s: 1, x: 0, y: 0 } : { s: 2.5, x: 0, y: 0 });
      g.t = now;
    }
  };

  const c = credit(p);
  return (
    <div class="viewer" role="dialog" aria-modal="true" aria-label={p.caption ?? t('viewer.label')}>
      <header class="viewer-top">
        <span class="viewer-n">{many ? `${i + 1} / ${photos.length}` : ''}</span>
        <button type="button" class="ib dark" aria-label={t('viewer.close')} onClick={closeViewer}><Icon name="close" /></button>
      </header>
      <div class="viewer-stage" ref={box} onPointerDown={onDown} onPointerMove={onMove} onPointerUp={onUp} onPointerCancel={onUp}>
        {p.thumb && !loaded && !broken && <img class="viewer-img blur" src={p.thumb} alt="" draggable={false} />}
        {broken
          ? <p class="viewer-err">{t('viewer.broken')}</p>
          : <img class="viewer-img" src={p.url} alt={p.caption ?? ''} draggable={false} decoding="async"
              style={{ transform: `translate(${z.x + (z.s === 1 ? drag : 0)}px, ${z.y}px) scale(${z.s})`, opacity: loaded ? 1 : 0, transition: drag || ptr.current.size ? 'none' : 'transform .2s' }}
              onLoad={() => setLoaded(true)} onError={() => setBroken(true)} />}
        {many && i > 0 && <button type="button" class="ib dark viewer-nav prev" aria-label={t('viewer.prev')} onClick={() => go(i - 1)}><Icon name="chev" /></button>}
        {many && i < photos.length - 1 && <button type="button" class="ib dark viewer-nav fwd" aria-label={t('viewer.next')} onClick={() => go(i + 1)}><Icon name="chev" /></button>}
      </div>
      <footer class="viewer-cap">
        {p.caption && <p>{p.caption}{p.verified === false && <span class="mark hypothesis">{t('story.probably')}</span>}</p>}
        {(c || p.page) && <small>{p.page ? <a href={p.page} target="_blank" rel="noopener">{c || t('hours.source')}</a> : c}</small>}
      </footer>
    </div>
  );
}
