import { useEffect, useState } from 'preact/hooks';
import { MAX_INCLUDE } from '../api/types';
import { errorText } from '../api/client';
import { fmtDist, fmtMin, t } from '../i18n';
import { distanceM, NOVGOROD } from '../lib/geo';
import { go, route } from '../lib/router';
import { routeSteps, routeTotals } from '../lib/routeMath';
import { share } from '../lib/share';
import { StopList } from '../route/StopList';
import { isRouteSaved, removeRoute, routeKey, routeTitle, saveRoute, savedRoutes } from '../state/library';
import { buildFromLink, built, routeShareHash } from '../state/routePlan';
import { startWalk } from '../state/walk';
import { Icon } from '../ui/Icons';
import { Bubble, Ottis } from '../ui/Ottis';
import { PlaceMap, type MapPlace } from '../ui/PlaceMap';
import { toast } from '../ui/Toast';
import { TopBar } from '../ui/TopBar';

const idsOf = (query: URLSearchParams) => (query.get('ids') ?? '').split(',').filter(Boolean).slice(0, MAX_INCLUDE);

export function RouteBuiltScreen() {
  const b = built.value;
  const q = route.value.query;
  const ids = idsOf(q);
  const want = ids.join('|');
  const [err, setErr] = useState<string | null>(null);
  const [attempt, setAttempt] = useState(0);
  void savedRoutes.value;

  useEffect(() => {
    if (!want) { if (!b) go('/route', undefined, true); return; }
    if (b && routeKey(b.route) === want) return;
    const c = new AbortController();
    setErr(null);
    buildFromLink(q, ids, c.signal).catch((e) => { if (!c.signal.aborted) setErr(errorText(e)); });
    return () => c.abort();
  }, [want, attempt]);

  if (!b && !want) return null;
  if (!b || (want && routeKey(b.route) !== want)) {
    return (
      <main class="screen route">
        <TopBar title={t('route.title')} flat />
        <div class="state">
          <Bubble delay={0}>{err ?? t('route.byLink')}</Bubble>
          <Ottis mood={err ? 'confused' : 'route'} width={84} />
          {err && <button class="btn ghost" onClick={() => setAttempt((n) => n + 1)}><span>{t('common.retry')}</span></button>}
        </div>
      </main>
    );
  }

  const r = b.route;
  const steps = routeSteps(r);
  const mapPlaces: MapPlace[] = steps.flatMap(({ place: p, order }) => (p.lat != null && p.lon != null
    ? [{ id: p.id, kind: p.kind, lat: p.lat, lon: p.lon, name: p.name, badge: String(order) }]
    : []));

  const line = r.geometry && r.geometry.length > 1 ? r.geometry : null;
  const frame: [number, number][] = line ?? [[b.origin.lat, b.origin.lon], ...mapPlaces.map((m) => [m.lat, m.lon] as [number, number])];
  const { places: nObjects, road: roadMin, visit: visitMin, total: totalMin } = routeTotals(r);
  const totalLine = roadMin != null && totalMin != null ? t('route.total', { t: fmtMin(totalMin), road: fmtMin(roadMin), visit: fmtMin(visitMin) })
    : totalMin != null ? `≈ ${fmtMin(totalMin)}` : '?';

  const open = (id: string) => go(`/place/${encodeURIComponent(id)}`, { route: '1' });
  const saved = isRouteSaved(r);
  const doSave = () => {
    if (saved) {
      const rec = savedRoutes.value.find((x) => routeKey(x.route) === routeKey(r));
      if (rec) removeRoute(rec.id);
      toast(t('common.unsaved'));
    } else { saveRoute({ route: r, origin: b.origin, prof: b.prof }); toast(t('route.savedToast')); }
  };

  return (
    <main class="screen route">
      <TopBar title={t('route.title')} flat right={
        <span class="bar-actions">
          <button class="ib" aria-label={t('common.share')} onClick={() => share(t('route.shareTitle', { t: routeTitle(r) }), routeShareHash(b))}><Icon name="share" /></button>
          <button class={`ib save${saved ? ' on' : ''}`} aria-pressed={saved} aria-label={saved ? t('common.unsave') : t('route.saveRoute')} onClick={doSave}><Icon name={saved ? 'bookmarkOn' : 'bookmark'} /></button>
        </span>
      } />
      <PlaceMap class="route-map big" interactive places={mapPlaces} me={b.origin} fitTo={frame} line={line}
        onSelect={open} fitNearest={mapPlaces.length} />
      <h2 class="route-title">{distanceM(b.origin, NOVGOROD) < 2500 ? t('route.center') : t('route.yours')}</h2>
      <div class="route-metrics">
        <span><Icon name="building" />{t('common.stops', { n: r.stops.length })} · {t('common.places', { n: nObjects })}</span>
        <span><Icon name="clock" />{totalLine}</span>
        {r.totalMeters != null && <span><Icon name="loc" />{fmtDist(r.totalMeters)}</span>}
        <span><Icon name={b.prof.transport === 'car' ? 'car' : 'walk'} />{b.prof.transport === 'car' ? t('common.car') : t('common.walking')}</span>
      </div>
      <p class="map-legend"><i aria-hidden="true" />{t('route.legendStart')}</p>

      <StopList route={r} transport={b.prof.transport} onOpen={open} />
      {r.message && <p class="ink-2 small">{r.message}</p>}
      {r.warnings.length > 0 && <p class="muted small">{r.warnings.join(' ')}</p>}

      <footer class="route-foot">
        <button class="btn play" disabled={!steps.length} onClick={() => { startWalk(b); go('/walk'); }}><span>{t('route.start')}</span><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M7 4.5v15l12-7.5z" fill="currentColor" /></svg></button>
      </footer>
    </main>
  );
}
