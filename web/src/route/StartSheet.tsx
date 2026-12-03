import { useEffect, useState } from 'preact/hooks';
import type { LatLon, Place } from '../api/types';
import { api } from '../api/client';
import { t } from '../i18n';
import { NOVGOROD } from '../lib/geo';
import type { Start } from '../state/routePlan';
import { Icon } from '../ui/Icons';
import { PlaceMap } from '../ui/PlaceMap';
import { kindLabel } from '../ui/kinds';
import { Row, Thumb } from '../ui/Row';
import { Sheet } from '../ui/Sheet';

export function StartSheet({ me, cur, onPick, onClose }: { me: LatLon | null; cur: Start; onPick: (s: Start) => void; onClose: () => void }) {
  const [mode, setMode] = useState<'list' | 'pin' | 'search'>('list');
  const [pin, setPin] = useState<LatLon | null>(cur.kind === 'pin' ? cur.at ?? null : null);
  const [q, setQ] = useState('');
  const [found, setFound] = useState<Place[]>([]);
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    if (mode !== 'search' || q.trim().length < 2) { setFound([]); return; }
    const c = new AbortController();
    const h = setTimeout(async () => {
      setBusy(true);
      try { setFound((await api.objects({ query: q.trim(), limit: 8 }, c.signal)).objects.filter((x) => x.lat != null)); } catch {   }
      if (!c.signal.aborted) setBusy(false);
    }, 300);
    return () => { c.abort(); clearTimeout(h); };
  }, [q, mode]);
  return (
    <Sheet label={t('route.from')} onClose={onClose}>
      <header class="tune-head">
        <h2 class="h2"><Icon name="loc" /> {t('route.from')}</h2>
        <button class="ib" aria-label={t('common.close')} onClick={onClose}><Icon name="close" /></button>
      </header>
      {mode === 'list' && (
        <div class="lib-list">
          <Row on={cur.kind === 'me'} lead={<Thumb icon="loc" />} title={me ? t('route.fromMe') : t('route.fromCenter')} onClick={() => onPick({ kind: 'me' })}>
            {!me && <small>{t('route.noGeoHint')}</small>}
          </Row>
          <Row on={cur.kind === 'pin'} lead={<Thumb icon="flag" />} title={t('route.fromPin')} onClick={() => setMode('pin')} />
          <Row on={cur.kind === 'place'} lead={<Thumb icon="search" />} title={t('route.fromSearch')} onClick={() => setMode('search')} />
          <Row on={cur.kind === 'auto'} lead={<Thumb icon="route" />} title={t('route.fromAuto')} onClick={() => onPick({ kind: 'auto' })}>
            <small>{t('route.fromAutoHint')}</small>
          </Row>
        </div>
      )}
      {mode === 'pin' && (
        <>
          <p class="ink-2 small">{t('route.pinHint')}</p>
          <PlaceMap class="pin-map" interactive autoFit={false} initial={{ ...(pin ?? me ?? NOVGOROD), zoom: 14 }} places={[]} me={me} pin={pin} onMapClick={setPin} />
          <div class="from-acts">
            <button class="btn ghost" onClick={() => setMode('list')}><span>{t('common.back')}</span></button>
            <button class="btn" disabled={!pin} onClick={() => pin && onPick({ kind: 'pin', at: pin, label: t('route.fromPin') })}><span>{t('route.use')}</span></button>
          </div>
        </>
      )}
      {mode === 'search' && (
        <>
          <form class="search" onSubmit={(e) => e.preventDefault()}>
            <Icon name="search" />
            <input type="search" autofocus placeholder={t('route.fromSearchPh')} value={q} onInput={(e) => setQ(e.currentTarget.value)} aria-label={t('route.fromSearch')} />
            {q && <button type="button" class="ib clear" aria-label={t('search.clear')} onClick={() => setQ('')}><Icon name="close" /></button>}
          </form>
          <ul class="lib-list">
            {found.map((x) => (
              <li key={x.id}>
                <Row lead={<Thumb photo={x.photo} kind={x.kind} />} title={x.name} onClick={() => onPick({ kind: 'place', at: { lat: x.lat!, lon: x.lon! }, label: x.name })}>
                  <small>{kindLabel(x.kind)}</small>
                </Row>
              </li>
            ))}
          </ul>
          {busy && <p class="muted small">{t('common.loadingSettings')}</p>}
          <button class="btn ghost" onClick={() => setMode('list')}><span>{t('common.back')}</span></button>
        </>
      )}
    </Sheet>
  );
}
