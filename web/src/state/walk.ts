import { signal } from '@preact/signals';
import type { LatLon, Place, Profile, Route } from '../api/types';
import { store } from '../lib/storage';
import { routeSteps } from '../lib/routeMath';
import { addWalk, hasCachedStory, NS, routeKey } from './library';
import { prefetchStory } from './stories';

const K_WALK = `${NS}walk.v1`;
export type StopStatus = 'todo' | 'visited' | 'skipped';
export interface WalkState { route: Route; origin: LatLon; prof: Profile; status: StopStatus[]; startedAt: string; finished: boolean }

export const walk = signal<WalkState | null>(store.get<WalkState>(K_WALK));
const save = (w: WalkState | null) => { walk.value = w; if (w) store.set(K_WALK, w); else store.remove(K_WALK); };

export const nextIndex = (w: WalkState) => w.status.findIndex((x) => x === 'todo');

export function startWalk(b: { route: Route; origin: LatLon; prof: Profile }): void {
  const w = walk.value;

  if (w && !w.finished && routeKey(w.route) === routeKey(b.route)) return;
  save({ ...b, status: routeSteps(b.route).map(() => 'todo'), startedAt: new Date().toISOString(), finished: false });
  prefetchNext();
}

function mark(st: StopStatus): void {
  const w = walk.value; if (!w) return;
  const i = nextIndex(w); if (i < 0) return;
  const status = [...w.status]; status[i] = st;
  const finished = !status.includes('todo');
  save({ ...w, status, finished });
  if (finished) addWalk({ route: w.route, origin: w.origin, prof: w.prof, startedAt: w.startedAt,
    visited: status.filter((x) => x === 'visited').length, skipped: status.filter((x) => x === 'skipped').length });
  else prefetchNext();
}

export function arrive(): Place | null {
  const w = walk.value; if (!w) return null;
  const i = nextIndex(w);
  const p = i >= 0 ? routeSteps(w.route)[i].place : null;
  mark('visited');
  return p;
}
export const skip = () => mark('skipped');
export const endWalk = () => save(null);

export function prefetchNext(): void {
  const w = walk.value; if (!w || w.finished) return;
  const i = nextIndex(w); if (i < 0) return;
  const p = routeSteps(w.route)[i]?.place;
  if (p && !hasCachedStory(p.id)) prefetchStory(p.id, w.prof);
}
