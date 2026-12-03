import type { RecognizeResult, StartArea, Health, LatLon, ObjectsResult, Place, ProfileSchema, Route, RouteRequest, Story, StoryEvent, SuggestResult } from './types';
import { distanceM, NOVGOROD } from '../lib/geo';
import { ApiError } from './client';
import { store } from '../lib/storage';

const KEY = 'ottisk.mock';

function detect(): boolean {
  const q = new URLSearchParams(location.search).get('mock') ?? new URLSearchParams(location.hash.split('?')[1] ?? '').get('mock');
  if (q === '1' || q === '0') store.set(KEY, q === '1');
  return store.get<boolean>(KEY) ?? import.meta.env.VITE_MOCK === '1';
}
let on: boolean | null = null;
export const isMock = (): boolean => (import.meta.env.DEV || import.meta.env.VITE_MOCK === '1') && (on ??= detect());

const delay = (ms: number, signal?: AbortSignal) => new Promise<void>((ok, fail) => {
  const t = setTimeout(ok, ms);
  signal?.addEventListener('abort', () => { clearTimeout(t); fail(new DOMException('aborted', 'AbortError')); }, { once: true });
});
const clone = <T>(v: T): T => structuredClone(v);
let pendingAnswers = 0;

export const mock = !(import.meta.env.DEV || import.meta.env.VITE_MOCK === '1') ? (null as never) : {
  async health(): Promise<Health> {
    await delay(100);
    return { status: 'degraded', checks: [{ name: 'mock', status: 'ok', detail: 'фронт на моках web/mocks' }] };
  },

  async profileSchema(): Promise<ProfileSchema> {
    await delay(150);
    return clone((await import('../../mocks/profile-schema.ru.json')).default as ProfileSchema);
  },

  async objects(p: { query?: string; at?: LatLon; radius?: number; limit?: number; bbox?: number[] }): Promise<ObjectsResult> {
    await delay(350);
    let list = clone((await import('../../mocks/objects.json')).default.objects) as ObjectsResult['objects'];
    const q = p.query?.trim().toLowerCase();
    if (q) list = list.filter((o) => o.name.toLowerCase().includes(q));
    const at = p.at;
    if (at) {
      const d = (o: (typeof list)[number]) => (o.lat != null && o.lon != null ? distanceM(at, { lat: o.lat, lon: o.lon }) : Infinity);
      list = list.filter((o) => q || d(o) <= (p.radius ?? 5000)).sort((a, b) => d(a) - d(b));
    }

    const far = !!p.bbox && !!at && distanceM(at, NOVGOROD) > 1500;
    if (far && ++pendingAnswers <= 2) return { objects: [], pending: true };
    return { objects: list.slice(0, p.limit ?? 10), pending: false };
  },

  async story(): Promise<Story> {
    await delay(2000);
    return clone((await import('../../mocks/story.json')).default as unknown as Story);
  },

  async storyStreamResponse(signal?: AbortSignal): Promise<Response> {
    let lines = (await import('../../mocks/story-stream.json')).default as unknown as { delayMs: number; line: StoryEvent }[];

    if (new URLSearchParams(location.search).get('mockError') === '1') {
      let n = 0;
      const cut = lines.findIndex((l) => l.line.type === 'block' && ++n === 3);
      lines = [...lines.slice(0, cut + 1), { delayMs: 800, line: { type: 'error', code: 'provider_unavailable', message: 'Модель не ответила.', traceId: 'mock' } }];
    }

    const slow = Math.max(0.1, Number(new URLSearchParams(location.search).get('mockSlow')) || 1);
    const enc = new TextEncoder();
    const body = new ReadableStream<Uint8Array>({
      async start(c) {
        try {
          const { withDemoTimeline } = await import('../story/demo');
          for (const l of lines) {
            await delay(l.delayMs * slow, signal);
            const text = JSON.stringify(withDemoTimeline(l.line)) + '\n';
            const cut = Math.floor(text.length / 2);
            c.enqueue(enc.encode(text.slice(0, cut)));
            c.enqueue(enc.encode(text.slice(cut)));
          }
          c.close();
        } catch (e) { c.error(e); }
      },
    });
    return new Response(body, { status: 200, headers: { 'Content-Type': 'application/x-ndjson; charset=utf-8' } });
  },

  async routesSuggest(): Promise<SuggestResult> {
    await delay(1200);
    return clone((await import('../../mocks/routes-suggest.json')).default as unknown as SuggestResult);
  },

  async recognize(signal?: AbortSignal): Promise<RecognizeResult> {
    await delay(1800, signal);
    const mode = new URLSearchParams(location.search).get('mockScan') ?? 'ambiguous';
    if (mode === 'unavailable') throw new ApiError('provider_not_configured', 'Распознавание недоступно', 503);
    const all = (await import('../../mocks/objects.json')).default.objects as unknown as Place[];
    const pick = (i: number) => clone(all[i % all.length]);
    if (mode === 'not_found') return { status: 'not_found', candidates: [] };
    if (mode === 'recognized') return { status: 'recognized', candidates: [pick(0)] };
    return { status: 'ambiguous', candidates: [pick(0), pick(1), pick(2)] };
  },

  async routesStarts(): Promise<StartArea[]> {
    await delay(500);
    return [
      { title: 'Кремль и Ярославово дворище', center: { lat: 58.5208, lon: 31.2755 }, count: 14, examples: [{ id: 'm1', name: 'Софийский собор', kind: 'temple' }, { id: 'm2', name: 'Кремль', kind: 'fortress' }, { id: 'm3', name: 'Грановитая палата', kind: 'building' }], walkMinutes: 79, carMinutes: 12 },
      { title: 'Юрьев монастырь', center: { lat: 58.4875, lon: 31.2805 }, count: 6, examples: [{ id: 'm4', name: 'Георгиевский собор', kind: 'temple' }, { id: 'm5', name: 'Юрьев монастырь', kind: 'monastery' }], walkMinutes: 95, carMinutes: 14 },
    ];
  },

  async routes(req: RouteRequest): Promise<Route> {
    await delay(1500);
    if (!req.include?.length) return clone((await import('../../mocks/route.json')).default as unknown as Route);

    const all = (await import('../../mocks/objects.json')).default.objects as unknown as Place[];
    const sg = (await import('../../mocks/routes-suggest.json')).default as unknown as SuggestResult;
    const left = req.include.map((id) => all.find((o) => o.id === id) ?? sg.points.find((x) => x.place.id === id)?.place).filter((p): p is Place => !!p && p.lat != null && p.lon != null);
    const stops: Route['stops'] = [];
    let cur: LatLon = req.origin;
    while (left.length) {
      left.sort((a, b) => distanceM(cur, a as LatLon) - distanceM(cur, b as LatLon));
      const p = left.shift()!;
      const m = Math.round(distanceM(cur, p as LatLon) * 1.25);
      const s = sg.points.find((x) => x.place.id === p.id);
      stops.push({ order: stops.length + 1, name: p.name, visitMinutes: s?.visitMinutes ?? 10, legMeters: m, legMinutes: Math.max(1, Math.round(m / 80)),
        points: [{ place: p, level: s?.level ?? 2, reason: s?.reason ?? '' }] });
      cur = p as LatLon;
    }
    if (stops.length >= 4) {
      const inside = stops.splice(0, 3).map((s, k) => ({ ...s.points[0], walkMinutes: k ? s.legMinutes : 0, walkMeters: k ? s.legMeters : 0, visitMinutes: s.visitMinutes }));
      stops.unshift({ order: 1, name: 'Новгородский кремль', visitMinutes: inside.reduce((a, p) => a + p.visitMinutes, 0), legMinutes: 3, legMeters: 210, points: inside.slice(0, 2), places: inside });
      stops.forEach((s, k) => { s.order = k + 1; });
    }
    const road = stops.reduce((a, s) => a + (s.legMinutes ?? 0), 0);
    return { stops, totalMinutes: road + stops.reduce((a, s) => a + s.visitMinutes, 0), totalMeters: stops.reduce((a, s) => a + (s.legMeters ?? 0), 0),
      geometry: null, message: null, warnings: ['Путь по дорогам не построен — на карте только точки.'] };
  },
};
