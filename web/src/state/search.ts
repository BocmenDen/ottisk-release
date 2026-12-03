import { useEffect, useState } from 'preact/hooks';
import type { LatLon, Place } from '../api/types';
import { api, errorText } from '../api/client';
import { addQuery } from './library';
import { rememberPlaces } from './places';

const TYPING_PAUSE_MS = 300;
const REMEMBER_AFTER_MS = 2000;

export interface Search {
  status: 'idle' | 'loading' | 'ready' | 'error';
  list: Place[];
  error?: string;

  asked?: string;
}

export function usePlaceSearch(query: string, at: LatLon | undefined) {
  const [search, setSearch] = useState<Search>({ status: 'idle', list: [] });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    const text = query.trim();
    if (text.length < 2) { setSearch({ status: 'idle', list: [] }); return; }
    const request = new AbortController();
    const ask = setTimeout(async () => {
      setSearch((old) => ({ ...old, status: 'loading' }));
      try {
        const { objects } = await api.objects({ query: text, at, limit: 20 }, request.signal);
        rememberPlaces(objects);
        if (!request.signal.aborted) setSearch({ status: 'ready', list: objects, asked: text });
      } catch (error) {
        if (!request.signal.aborted) setSearch({ status: 'error', list: [], error: errorText(error) });
      }
    }, TYPING_PAUSE_MS);
    const remember = setTimeout(() => { if (!request.signal.aborted) addQuery(text); }, REMEMBER_AFTER_MS);
    return () => { request.abort(); clearTimeout(ask); clearTimeout(remember); };
  }, [query, attempt, at?.lat]);

  return { search, retry: () => setAttempt((n) => n + 1) };
}
