import type { Place } from '../api/types';

const cache = new Map<string, Place>();

export const rememberPlaces = (list: Place[]) => { for (const p of list) cache.set(p.id, { ...cache.get(p.id), ...p }); };
export const placeById = (id: string): Place | null => cache.get(id) ?? null;
