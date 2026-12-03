import { useEffect, useRef, useState } from 'preact/hooks';
import type { Place } from '../api/types';
import { distanceM, fmtDist, walkMinutes } from '../lib/geo';
import { go, route } from '../lib/router';
import { nearby, loadNearby } from '../state/nearby';
import { addQuery } from '../state/library';
import { usePlaceSearch } from '../state/search';
import { Icon } from '../ui/Icons';
import { Bubble, Ottis, type Mood } from '../ui/Ottis';
import { TopBar } from '../ui/TopBar';
import { PlaceCard } from '../ui/PlaceCard';
import { t } from '../i18n';

export function SearchScreen() {
  const [q, setQ] = useState(route.value.query.get('q') ?? '');
  const input = useRef<HTMLInputElement>(null);
  useEffect(() => { loadNearby(); const el = input.current; if (el) { el.focus(); el.setSelectionRange(el.value.length, el.value.length); } }, []);
  const at = nearby.value.located?.real ? nearby.value.located.at : undefined;

  const { search: s, retry } = usePlaceSearch(q, at);

  useEffect(() => { go('/search', q.trim() ? { q: q.trim() } : undefined, true); }, [q]);

  const open = (p: Place) => { addQuery(q); go(`/place/${encodeURIComponent(p.id)}`); };
  const dist = (p: Place) => (at && nearby.value.located?.real && p.lat != null && p.lon != null ? distanceM(at, { lat: p.lat, lon: p.lon }) : null);

  return (
    <main class="screen search-screen">
      <TopBar title={t('search.title')} flat />
      <form class="search" onSubmit={(e) => { e.preventDefault(); input.current?.blur(); addQuery(q); }}>
        <Icon name="search" />
        <input ref={input} type="search" enterKeyHint="search" placeholder={t('home.searchPh')} autocomplete="off" value={q}
          onInput={(e) => setQ(e.currentTarget.value)} aria-label={t('home.searchPh')} />
        {q && <button type="button" class="ib clear" aria-label={t('search.clear')} onClick={() => { setQ(''); input.current?.focus(); }}><Icon name="close" /></button>}
      </form>

      {s.status === 'idle' && <Hint text={t('search.hint')} />}
      {s.status === 'loading' && s.list.length === 0 && <Hint text={t('search.looking')} mood="search" />}
      {s.status === 'error' && (
        <>
          <Hint text={s.error ?? t('search.fail')} mood="confused" />
          <button class="btn ghost" onClick={retry}><span>{t('common.retry')}</span></button>
        </>
      )}
      {s.status === 'ready' && s.list.length === 0 && s.asked === q.trim() && <Hint text={t('search.none', { q: s.asked ?? q.trim() })} mood="confused" />}
      {s.list.length > 0 && (
        <ul class="result-list" aria-busy={s.status === 'loading'}>
          {s.list.map((p) => {
            const m = dist(p);
            return <li key={p.id}><PlaceCard place={p} meta={m != null ? `≈ ${fmtDist(m)} · ${walkMinutes(m)} ${t('common.min')}` : null} onOpen={() => open(p)} /></li>;
          })}
        </ul>
      )}
    </main>
  );
}

function Hint({ text, mood = 'idle' }: { text: string; mood?: Mood }) {
  return (
    <div class="state">
      <Bubble delay={0}>{text}</Bubble>
      <Ottis mood={mood} width={84} />
    </div>
  );
}
