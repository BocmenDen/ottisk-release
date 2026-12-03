import { signal } from '@preact/signals';
import type { LatLon, Profile, Route, StartArea, SuggestPoint, SuggestResult } from '../api/types';
import { MAX_INCLUDE } from '../api/types';
import { api, errorText } from '../api/client';
import { t } from '../i18n';
import { NOVGOROD } from '../lib/geo';
import { go, href } from '../lib/router';
import { routeSteps, type Estimate } from '../lib/routeMath';
import { addRouteVisit } from './library';
import { loadNearby, nearby } from './nearby';
import { rememberPlaces } from './places';
import { LANG_EVENT, saveProfile, seen, withOverride } from './profile';
import { removeFromRouteSet, routeSet } from './routeset';

export interface Start { kind: 'me' | 'pin' | 'place' | 'auto'; at?: LatLon; label?: string }
export interface Plan { prof: Profile; origin: LatLon; real: boolean; result: SuggestResult; picked: string[]; start?: Start }
export interface Built { route: Route; origin: LatLon; prof: Profile }

export const plan = signal<Plan | null>(null);
export const built = signal<Built | null>(null);

export const startAreas = signal<StartArea[]>([]);
export const busy = signal<'suggest' | 'route' | 'starts' | null>(null);
export const failure = signal<{ text: string; retry: () => void } | null>(null);

window.addEventListener(LANG_EVENT, () => { plan.value = null; });

let request: AbortController | null = null;

let keepPlan = false;

export function openPlanScreen(): void {
  if (!keepPlan) plan.value = null;
  keepPlan = false;
  startAreas.value = plan.value?.result.starts ?? [];
  busy.value = null;
  failure.value = null;
}

export const cancelRouteRequests = () => request?.abort();

function originOf(start: Start): LatLon {
  const located = nearby.value.located;
  return start.at ?? (located?.real ? located.at : NOVGOROD);
}

export interface SuggestRequest {
  start: Start;

  changes: Partial<Profile>;

  remember: boolean;
}

export async function suggest({ start, changes, remember }: SuggestRequest): Promise<boolean> {
  if (remember) {
    const { timeBudgetMinutes: _once, ...keep } = changes;
    saveProfile(keep);
  }
  const prof = withOverride(changes);
  request?.abort();
  const current = (request = new AbortController());
  const retry = () => { suggest({ start, changes, remember }); };
  failure.value = null;
  startAreas.value = [];

  busy.value = start.kind === 'auto' ? 'starts' : 'suggest';
  try {
    if (!nearby.value.located) await loadNearby();
    const origin = originOf(start);
    const base = { origin, profile: prof, seen: seen.value };
    if (start.kind === 'auto') {
      const areas = await api.routesStarts(base, current.signal);
      if (current.signal.aborted) return false;
      startAreas.value = areas;
      if (!areas.length) failure.value = { text: t('route.noStarts'), retry };
      return false;
    }
    const must = routeSet.value;
    const result = await api.routesSuggest({ ...base, mustInclude: must.map((place) => place.id) }, current.signal);
    const merged = withRequiredPoints(result);
    rememberPlaces(merged.points.map((point) => point.place));
    const picked = merged.points
      .filter((point) => point.preselected || must.some((place) => place.id === point.place.id))
      .map((point) => point.place.id)
      .slice(0, MAX_INCLUDE);
    plan.value = { prof, origin, real: !!nearby.value.located?.real, result: merged, start, picked };

    if (!merged.points.length) {
      let areas = result.starts ?? [];
      if (!areas.length) { try { areas = await api.routesStarts(base, current.signal); } catch {   } }
      if (!current.signal.aborted) startAreas.value = areas;
    }
    return true;
  } catch (error) {
    if (!current.signal.aborted) failure.value = { text: errorText(error), retry };
    return false;
  } finally {
    if (!current.signal.aborted) busy.value = null;
  }
}

function withRequiredPoints(result: SuggestResult): SuggestResult {
  const have = new Set(result.points.map((point) => point.place.id));
  const missing: SuggestPoint[] = routeSet.value
    .filter((place) => !have.has(place.id) && place.lat != null)
    .map((place) => ({ place, level: 2, reason: '', see: '', visitMinutes: 10, preselected: true, required: true }));
  return { ...result, points: [...missing, ...result.points] };
}

export function togglePoint(id: string): void {
  const current = plan.value;
  if (!current) return;
  const on = current.picked.includes(id);
  if (!on && current.picked.length >= MAX_INCLUDE) return;

  if (on && current.result.points.find((point) => point.place.id === id)?.required) removeFromRouteSet(id);
  plan.value = { ...current, picked: on ? current.picked.filter((x) => x !== id) : [...current.picked, id] };
}

export async function buildRoute(estimate: Estimate): Promise<void> {
  const current = plan.value;
  if (!current || !estimate.order.length) return;
  const own = (request = new AbortController());
  busy.value = 'route';
  failure.value = null;
  try {
    const include = estimate.order.map((point) => point.place.id);
    const route = await api.routes({ origin: current.origin, profile: current.prof, seen: seen.value, include }, own.signal);
    built.value = { route, origin: current.origin, prof: current.prof };
    addRouteVisit(built.value);
    keepPlan = true;
    go('/route/built');
  } catch (error) {
    if (!own.signal.aborted) failure.value = { text: errorText(error), retry: () => { buildRoute(estimate); } };
  } finally {
    if (!own.signal.aborted) busy.value = null;
  }
}

export function openBuilt(route: Built): void {
  built.value = route;
  go('/route/built');
}

export const routeShareHash = (b: Built) => href('/route/built', {
  o: `${b.origin.lat.toFixed(5)},${b.origin.lon.toFixed(5)}`,
  t: b.prof.transport,
  ids: routeSteps(b.route).map((step) => step.place.id).join(','),
});

export async function buildFromLink(query: URLSearchParams, ids: string[], signal: AbortSignal): Promise<void> {
  const [lat, lon] = (query.get('o') ?? '').split(',').map(Number);
  const origin = Number.isFinite(lat) && Number.isFinite(lon) ? { lat, lon } : NOVGOROD;
  const prof = withOverride({ transport: query.get('t') === 'car' ? 'car' : 'walk' });
  const route = await api.routes({ origin, profile: prof, seen: seen.value, include: ids }, signal);
  rememberPlaces(routeSteps(route).map((step) => step.place));
  built.value = { route, origin, prof };
  addRouteVisit(built.value);
}
