import { useEffect, useRef, useState } from 'preact/hooks';
import { darkTheme } from '../../state/theme';
import { kindIcon } from '../kinds';
import type { MapProps as Props, MapView } from '../mapTypes';

const TILE = 256;
const PIN = '<svg viewBox="0 0 34 42"><path d="M17 40S3 26 3 16a14 14 0 0 1 28 0c0 10-14 24-14 24z" fill="#fbf6ee" stroke="#3a2a20" stroke-width="1.8"/></svg>';
const CLUSTER_PX = 46;
const esc = (s: string) => s.replace(/[&<>"]/g, (c) => `&#${c.charCodeAt(0)};`);

const px = (lon: number, z: number) => ((lon + 180) / 360) * TILE * 2 ** z;
const py = (lat: number, z: number) => { const s = Math.sin((lat * Math.PI) / 180); return (0.5 - Math.log((1 + s) / (1 - s)) / (4 * Math.PI)) * TILE * 2 ** z; };
const lonOf = (x: number, z: number) => (x / (TILE * 2 ** z)) * 360 - 180;
const latOf = (y: number, z: number) => { const n = Math.PI - (2 * Math.PI * y) / (TILE * 2 ** z); return (180 / Math.PI) * Math.atan(0.5 * (Math.exp(n) - Math.exp(-n))); };

function fitView(pts: [number, number][], w: number, h: number, pad: { tl: [number, number]; br: [number, number] }, maxZoom: number) {
  const aw = Math.max(40, w - pad.tl[0] - pad.br[0]), ah = Math.max(40, h - pad.tl[1] - pad.br[1]);
  let z = maxZoom;
  for (; z > 3; z--) {
    const xs = pts.map((q) => px(q[1], z)), ys = pts.map((q) => py(q[0], z));
    if (Math.max(...xs) - Math.min(...xs) <= aw && Math.max(...ys) - Math.min(...ys) <= ah) break;
  }
  const xs = pts.map((q) => px(q[1], z)), ys = pts.map((q) => py(q[0], z));
  const cx = (Math.min(...xs) + Math.max(...xs)) / 2 - (pad.tl[0] - pad.br[0]) / 2;
  const cy = (Math.min(...ys) + Math.max(...ys)) / 2 - (pad.tl[1] - pad.br[1]) / 2;
  return { lat: latOf(cy, z), lon: lonOf(cx, z), zoom: z };
}

const THEME = [
  { tags: { any: ['landscape'] }, elements: 'geometry', stylers: [{ color: '#f1e7d6' }] },
  { tags: { any: ['water'] }, elements: 'geometry', stylers: [{ color: '#d6dccb' }] },
  { tags: { any: ['vegetation', 'park'] }, elements: 'geometry', stylers: [{ color: '#e1e3c6' }] },
  { tags: { any: ['road'] }, elements: 'geometry.fill', stylers: [{ color: '#fbf3e4' }] },
  { tags: { any: ['road'] }, elements: 'geometry.outline', stylers: [{ color: '#d9c7ad' }] },
  { tags: { any: ['building'] }, elements: 'geometry', stylers: [{ color: '#e6d6bd' }] },
];

const DARK_THEME = [
  { tags: { any: ['landscape'] }, elements: 'geometry', stylers: [{ color: '#2b231d' }] },
  { tags: { any: ['water'] }, elements: 'geometry', stylers: [{ color: '#1d2a2c' }] },
  { tags: { any: ['vegetation', 'park'] }, elements: 'geometry', stylers: [{ color: '#2d3123' }] },
  { tags: { any: ['road'] }, elements: 'geometry.fill', stylers: [{ color: '#4b3d31' }] },
  { tags: { any: ['road'] }, elements: 'geometry.outline', stylers: [{ color: '#241d18' }] },
  { tags: { any: ['building'] }, elements: 'geometry', stylers: [{ color: '#382d24' }] },
];

export function YandexMap(p: Props) {
  const el = useRef<HTMLDivElement>(null);
  const map = useRef<any>(null);
  const kids = useRef<{ marks: any[]; line: any; me: any; pin: any }>({ marks: [], line: null, me: null, pin: null });
  const cb = useRef(p);
  cb.current = p;
  const lastMarkerClick = useRef(0);
  const view = useRef({ lat: 58.5196, lon: 31.2775, zoom: 14 });
  const [ready, setReady] = useState(false);
  const interactive = p.interactive !== false;

  const size = () => ({ w: el.current?.clientWidth ?? 360, h: el.current?.clientHeight ?? 400 });
  const add = (child: any) => { map.current?.addChild(child); return child; };
  const drop = (child: any) => { try { if (child) map.current?.removeChild(child); } catch {   } };

  const emitMove = () => {
    const { w, h } = size(), v = view.current;
    if (w < 40 || h < 40) return;
    const cx = px(v.lon, v.zoom), cy = py(v.lat, v.zoom);
    const o: MapView = { s: latOf(cy + h / 2, v.zoom), n: latOf(cy - h / 2, v.zoom), w: lonOf(cx - w / 2, v.zoom), e: lonOf(cx + w / 2, v.zoom), lat: v.lat, lon: v.lon, zoom: v.zoom };
    cb.current.onMove?.(o);
  };

  const mkEl = (cls: string, html: string) => { const d = document.createElement('div'); d.className = cls; d.innerHTML = html; return d; };
  const marker = (lat: number, lon: number, node: HTMLElement, z = 0) => new ymaps3.YMapMarker({ coordinates: [lon, lat], zIndex: 2000 + z }, node);

  const fly = (lat: number, lon: number, zoom: number) => map.current?.update({ location: { center: [lon, lat], zoom, duration: 500 } });

  useEffect(() => {
    let alive = true;
    let ro: ResizeObserver | null = null;
    (async () => {
      const { YMap, YMapDefaultSchemeLayer, YMapDefaultFeaturesLayer, YMapListener } = ymaps3;
      if (!alive || !el.current) return;
      const ini = cb.current.initial ?? { lat: 58.5196, lon: 31.2775, zoom: 14 };
      view.current = { ...ini };
      const dark = darkTheme.peek();
      const m = new YMap(el.current, { theme: dark ? 'dark' : 'light', location: { center: [ini.lon, ini.lat], zoom: ini.zoom }, ...(interactive ? {} : { behaviors: [] }) });
      map.current = m;
      try { m.addChild(new YMapDefaultSchemeLayer({ customization: dark ? DARK_THEME : THEME })); } catch { m.addChild(new YMapDefaultSchemeLayer({})); }
      m.addChild(new YMapDefaultFeaturesLayer({}));

      m.addChild(new YMapListener({
        layer: 'any',
        onUpdate: ({ location, mapInAction }: any) => {
          if (!location?.center) return;
          view.current = { lon: location.center[0], lat: location.center[1], zoom: location.zoom };
          if (mapInAction === false || mapInAction === undefined) { if (cb.current.cluster) draw(); emitMove(); }
        },
        onClick: (_obj: unknown, ev: any) => {
          if (Date.now() - lastMarkerClick.current < 250 || !ev?.coordinates) return;
          cb.current.onMapClick?.({ lat: ev.coordinates[1], lon: ev.coordinates[0] });
        },
      }));
      setReady(true);
      emitMove();

      ro = new ResizeObserver(() => { map.current?.update({}); emitMove(); });
      ro.observe(el.current);
    })().catch(() => {   });
    return () => { alive = false; ro?.disconnect(); try { map.current?.destroy(); } catch {   } map.current = null; kids.current = { marks: [], line: null, me: null, pin: null }; };
  }, []);

  const draw = () => {
    const m = map.current; if (!m) return;
    const q = cb.current;
    for (const c of kids.current.marks) drop(c);
    kids.current.marks = [];
    const z = view.current.zoom;
    const groups = new Map<string, typeof q.places>();
    const single: typeof q.places = [];
    for (const x of q.places) {
      if (!q.cluster || x.badge || x.id === q.selectedId) { single.push(x); continue; }
      const k = `${Math.floor(px(x.lon, z) / CLUSTER_PX)}:${Math.floor(py(x.lat, z) / CLUSTER_PX)}`;
      (groups.get(k) ?? groups.set(k, []).get(k)!).push(x);
    }
    for (const g of groups.values()) {
      if (g.length === 1) { single.push(g[0]); continue; }
      const lat = g.reduce((a, x) => a + x.lat, 0) / g.length, lon = g.reduce((a, x) => a + x.lon, 0) / g.length;
      const node = mkEl('ym-anchor ym-center', `<div class="mk-cluster"><b>${g.length}</b></div>`);
      if (interactive) node.addEventListener('click', () => {
        lastMarkerClick.current = Date.now();
        const { w, h } = size();
        const v = fitView(g.map((x) => [x.lat, x.lon] as [number, number]), w, h, { tl: [60, 60], br: [60, 60] }, 18);
        fly(v.lat, v.lon, Math.min(18, Math.max(v.zoom, z + 1)));
      });
      kids.current.marks.push(add(marker(lat, lon, node, 1)));
    }
    for (const x of single) {
      const node = mkEl('ym-anchor ym-bottom', `<div class="mk${q.big ? ' big' : ''}${x.id === q.selectedId ? ' sel' : ''}" data-id="${esc(x.id)}" title="${esc(x.name)}">${PIN}<i><svg><use href="#i-${kindIcon(x.kind)}"/></svg></i>${x.badge ? `<b class="mk-badge">${esc(x.badge)}</b>` : ''}</div>`);
      if (interactive) node.addEventListener('click', (e) => { e.stopPropagation(); lastMarkerClick.current = Date.now(); cb.current.onSelect?.(x.id); });
      kids.current.marks.push(add(marker(x.lat, x.lon, node, x.badge ? 2 : x.id === q.selectedId ? 1 : 0)));
    }
  };
  useEffect(() => { if (ready) draw(); }, [ready, p.places, p.big, p.cluster, p.selectedId]);

  useEffect(() => {
    if (!ready) return;
    drop(kids.current.line); kids.current.line = null;
    if (p.line && p.line.length > 1) {
      kids.current.line = add(new ymaps3.YMapFeature({
        geometry: { type: 'LineString', coordinates: p.line.map(([la, lo]) => [lo, la]) },
        style: { stroke: [{ color: '#b8643f', width: 4 }] },
      }));
    }
  }, [ready, p.line]);

  useEffect(() => {
    if (!ready) return;
    drop(kids.current.me); kids.current.me = null;
    if (p.me) kids.current.me = add(marker(p.me.lat, p.me.lon, mkEl('ym-anchor ym-center', `<div class="${p.big ? 'me-ring' : 'me-dot'}"></div>`), 5));
  }, [ready, p.me?.lat, p.me?.lon, p.big]);

  useEffect(() => {
    if (!ready) return;
    drop(kids.current.pin); kids.current.pin = null;
    if (p.pin) kids.current.pin = add(marker(p.pin.lat, p.pin.lon, mkEl('ym-anchor ym-bottom', '<div class="mk-pin"><svg viewBox="0 0 34 42"><path d="M17 40S3 26 3 16a14 14 0 0 1 28 0c0 10-14 24-14 24z" fill="#a14e30" stroke="#3a2a20" stroke-width="1.8"/><circle cx="17" cy="16" r="5" fill="#fff8f1"/></svg></div>'), 4));
  }, [ready, p.pin?.lat, p.pin?.lon]);

  useEffect(() => {
    if (!ready || p.autoFit === false) return;
    const pts = p.places.map((x) => [x.lat, x.lon] as [number, number]);
    const pad = p.fitPadding ?? { tl: [36, 36], br: [36, 36] };
    const { w, h } = size();
    const base = !p.me ? (p.fitTo && p.fitTo.length > 1 ? p.fitTo : pts) : [[p.me.lat, p.me.lon] as [number, number], ...pts.slice(0, p.fitNearest ?? 3)];
    if (!base.length) return;
    const v = fitView(base, w, h, pad, p.big ? 15 : 16);
    map.current?.update({ location: { center: [v.lon, v.lat], zoom: v.zoom } });
  }, [ready, p.me?.lat, p.me?.lon, p.places.map((x) => x.id).join('|')]);

  useEffect(() => { if (ready && p.flyTo) fly(p.flyTo.lat, p.flyTo.lon, p.flyTo.zoom ?? Math.max(view.current.zoom, 15)); }, [ready, p.flyTo?.n]);

  useEffect(() => {
    if (!ready || !interactive || !p.selectedId) return;
    const x = p.places.find((q) => q.id === p.selectedId);
    if (x) fly(x.lat, x.lon, Math.max(view.current.zoom, 15));
  }, [ready, p.selectedId]);

  return <div ref={el} class={`${p.class ?? ''} ym-map`} />;
}
