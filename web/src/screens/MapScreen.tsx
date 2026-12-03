import { useEffect, useMemo, useRef, useState } from 'preact/hooks';
import type { LatLon, Place } from '../api/types';
import { MAX_INCLUDE } from '../api/types';
import { distanceM, fmtDist, NOVGOROD, walkMinutes } from '../lib/geo';
import { back, go, href, route } from '../lib/router';
import { t } from '../i18n';
import { isSaved, knownPlace, savedPlaces, toggleSaved } from '../state/library';
import { inView, loadView, mapData, MIN_ZOOM, poolPlaces, poolVersion, stopRetries, type PlaceXY } from '../state/mapview';
import { loadNearby, nearby } from '../state/nearby';
import { placeById, rememberPlaces } from '../state/places';
import { inRouteSet, routeSet, toggleRouteSet } from '../state/routeset';
import { Icon } from '../ui/Icons';
import { Ottis } from '../ui/Ottis';
import { PlaceMap, type MapPlace, type MapView } from '../ui/PlaceMap';
import { toast } from '../ui/Toast';
import { kindLabel } from '../ui/kinds';
import { Row, Thumb } from '../ui/Row';

const SHOWN = 8;
const ON_MAP = 80;

export function MapScreen() {
  useEffect(() => { loadNearby(); }, []);
  const near = nearby.value;
  const me: LatLon | null = near.located?.real ? near.located.at : null;

  const [view, setView] = useState<MapView | null>(null);
  const lastView = useRef<MapView | null>(null);
  const timer = useRef(0);
  const [sel, setSel] = useState<Place | null>(null);
  const [fly, setFly] = useState<{ lat: number; lon: number; zoom?: number; n: number } | null>(null);
  const flyN = useRef(0);

  const goTo = (at: LatLon, zoom?: number) => setFly({ lat: at.lat, lon: at.lon, zoom, n: ++flyN.current });
  void poolVersion.value; void routeSet.value; void savedPlaces.value;
  const data = mapData.value;

  const want = route.value.query.get('p');
  useEffect(() => {
    const p = want ? placeById(want) ?? knownPlace(want) : null;
    if (p && p.lat != null && p.lon != null) { setSel(p); goTo({ lat: p.lat, lon: p.lon }, 16); }
  }, [want]);

  const flew = useRef(false);
  const touched = useRef(false);
  const touch = () => { touched.current = true; };
  useEffect(() => { if (me && !flew.current && !want) { flew.current = true; if (!touched.current) goTo(me); } }, [me?.lat, me?.lon]);

  const onMove = (v: MapView) => {
    lastView.current = v;
    clearTimeout(timer.current);
    timer.current = window.setTimeout(() => { setView(v); loadView(v); }, 400);
  };
  useEffect(() => () => { clearTimeout(timer.current); stopRetries(); }, []);

  useEffect(() => { if (data.status === 'idle' && lastView.current) loadView(lastView.current); }, [data.status]);

  const ref: LatLon = me ?? (view ? { lat: view.lat, lon: view.lon } : NOVGOROD);
  const visible = useMemo(() => {
    if (!view) return [] as (PlaceXY & { meters: number })[];
    return poolPlaces().filter((p) => inView(view, p)).map((p) => ({ ...p, meters: distanceM(ref, p) })).sort((a, b) => a.meters - b.meters);
  }, [view, poolVersion.value, ref.lat, ref.lon]);

  const mapPlaces: MapPlace[] = useMemo(() => {
    const list = visible.slice(0, ON_MAP).map((p) => ({ id: p.id, kind: p.kind, lat: p.lat, lon: p.lon, name: p.name }));
    if (sel && sel.lat != null && sel.lon != null && !list.some((x) => x.id === sel.id)) list.push({ id: sel.id, kind: sel.kind, lat: sel.lat, lon: sel.lon, name: sel.name });
    return list;
  }, [visible, sel?.id]);

  const select = (id: string) => {
    const p = visible.find((x) => x.id === id) ?? (sel?.id === id ? sel : null) ?? placeById(id);
    if (p) { rememberPlaces([p]); setSel(p); }
  };
  const distText = (p: Place) => {

    if (!me || p.lat == null || p.lon == null) return '';
    const m = distanceM(me, { lat: p.lat, lon: p.lon });
    return `≈ ${fmtDist(m)} · ${walkMinutes(m)} ${t('common.min')}`;
  };

  const locate = async () => {
    if (me) { goTo(me); return; }
    await loadNearby(true);
    const l = nearby.value.located;
    if (l?.real) goTo(l.at); else toast(t('map.noGeo'));
  };

  const say = data.status === 'error' ? t('map.errShort')
    : data.tooFar ? t('map.zoomIn')
    : data.pending ? t('map.pending')
    : data.status !== 'ready' && visible.length === 0 ? t('map.searching')
    : visible.length === 0 ? t('map.emptyHere')
    : t('map.ready');

  const nothing = visible.length === 0 && !data.pending && data.status !== 'loading' && data.status !== 'idle';
  const full = routeSet.value.length >= MAX_INCLUDE;

  return (
    <main class="screen fill mapscreen">
      <header class="bar">
        <button class="ib" aria-label={t('common.back')} onClick={back}><Icon name="back" /></button>
        <h1>{t('map.title')}</h1>
        <span class="ib" aria-hidden="true" />
      </header>

      <div class="mapwrap" onPointerDownCapture={touch} onWheelCapture={touch}>
        <PlaceMap class="map-full" big interactive cluster autoFit={false} initial={{ ...NOVGOROD, zoom: 15 }}
          places={mapPlaces} me={me} selectedId={sel?.id ?? null} onSelect={select} onMove={onMove} flyTo={fly}
          onMapClick={() => setSel(null)} />
        {!me && <p class="map-cap">{t('map.centerCap')}</p>}
        {data.status === 'loading' && <i class="map-spin" aria-label={t('map.searching')} />}
        <button class="ib outlined map-locate" aria-label={t('map.toMe')} onClick={locate}><Icon name="loc" /></button>
      </div>

      <section class="sheet">
        {sel ? (
          <article class="selcard" aria-label={sel.name}>
            <button class="ib selcard-x" aria-label={t('common.close')} onClick={() => setSel(null)}><Icon name="close" /></button>
            <div class="selcard-top">
              <Thumb photo={sel.photo} kind={sel.kind} />
              <span class="row-text">
                <b>{sel.name}</b>
                <small class="about">{sel.about || kindLabel(sel.kind)}</small>
                {distText(sel) && <small>{distText(sel)}</small>}
              </span>
            </div>
            <div class="selcard-acts">
              <button class="btn sm" onClick={() => { rememberPlaces([sel]); go(`/place/${encodeURIComponent(sel.id)}`); }}><Icon name="book" /><span>{t('map.tell')}</span></button>
              <button class={`btn sm ghost${inRouteSet(sel.id) ? ' on' : ''}`} aria-pressed={inRouteSet(sel.id)} disabled={!inRouteSet(sel.id) && full}
                onClick={() => { if (!toggleRouteSet(sel)) toast(t('route.maxPoints', { n: MAX_INCLUDE })); }}>
                <Icon name={inRouteSet(sel.id) ? 'check' : 'route'} /><span>{inRouteSet(sel.id) ? t('map.inRoute') : t('map.toRoute')}</span>
              </button>
              <button class={`btn sm ghost${isSaved(sel.id) ? ' on' : ''}`} aria-pressed={isSaved(sel.id)}
                onClick={() => toast(toggleSaved(sel) ? t('common.saved') : t('common.unsaved'))}>
                <Icon name={isSaved(sel.id) ? 'bookmarkOn' : 'bookmark'} /><span>{t('map.fav')}</span>
              </button>
            </div>
          </article>
        ) : (
          <>
            <div class="sheet-head">
              <h2 class="h3 sheet-title">{t('map.nearest')}</h2>
              <Ottis mood={data.status === 'loading' ? 'route' : data.status === 'error' ? 'confused' : 'idle'} width={48} />
            </div>
            {!nothing && <p class="map-say" role="status">{say}</p>}
            {nothing ? (
              <div class="map-empty">
                <p role="status">{data.tooFar ? t('map.zoomIn') : data.status === 'error' ? data.error : t('map.emptyHere')}</p>
                <button class="btn ghost sm" onClick={() => goTo(NOVGOROD, Math.max(MIN_ZOOM + 3, 15))}><span>{t('map.showCenter')}</span></button>
              </div>
            ) : (
              <div class="near">
                {visible.length === 0 ? <div class="row place skeleton" aria-busy="true" /> : visible.slice(0, SHOWN).map((p) => (
                  <Row key={p.id} class="place" lead={<Thumb photo={p.photo} kind={p.kind} />} title={p.name} label={p.name} onClick={() => { select(p.id); goTo(p); }}>
                    <small class="one">{p.about || kindLabel(p.kind)}</small>
                    {distText(p) && <small>{distText(p)}</small>}
                  </Row>
                ))}
              </div>
            )}
          </>
        )}
        <a class="btn" href={href('/route')}>
          <span>{routeSet.value.length ? t('map.buildN', { n: routeSet.value.length }) : t('home.route')}</span><Icon name="arrow" />
        </a>
      </section>
    </main>
  );
}
