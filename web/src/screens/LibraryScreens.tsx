import type { ComponentChildren } from 'preact';
import type { Place } from '../api/types';
import { fmtDist } from '../lib/geo';
import { go, href, route } from '../lib/router';
import { fmtMin, locale } from '../i18n';
import { toast } from '../ui/Toast';
import { rememberPlaces } from '../state/places';
import {
  clearHistory, fmtWhen, hasCachedStory, history, removeHistory, restoreHistory, removeRoute, savedPlaces, savedRoutes, walks,
  type HistoryItem, type RouteRecord,
} from '../state/library';
import { ConfirmButton } from '../ui/Actions';
import { Icon } from '../ui/Icons';
import { Bubble, Ottis } from '../ui/Ottis';
import { PlaceCard } from '../ui/PlaceCard';
import { Row, Thumb } from '../ui/Row';
import { TopBar } from '../ui/TopBar';
import { NovgorodSketch } from '../ui/Sketch';
import { kindLabel } from '../ui/kinds';
import { openBuilt } from '../state/routePlan';
import { routeSteps } from '../lib/routeMath';
import { t } from '../i18n';

const dayLabel = (iso: string) => {
  const d = new Date(iso), t0 = new Date();
  const day = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime();
  const diff = Math.round((day(t0) - day(d)) / 86400000);
  return diff === 0 ? t('lib.today') : diff === 1 ? t('lib.yesterday') : d.toLocaleDateString(locale(), { day: 'numeric', month: 'long' });
};

export const openPlace = (p: Place) => { rememberPlaces([p]); go(`/place/${encodeURIComponent(p.id)}`); };

export function Empty({ text, children }: { text: string; children?: ComponentChildren }) {
  return (
    <div class="state">
      <Bubble delay={0}>{text}</Bubble>
      <Ottis width={84} />
      {children}
      <NovgorodSketch class="empty-sketch" />
    </div>
  );
}

export function HistoryScreen() {
  const list = history.value;
  const del = (h: HistoryItem) => { removeHistory(h.id); toast(t('lib.removed'), { label: t('common.undo'), run: () => restoreHistory(h) }); };
  const groups: { key: string; label: string; items: HistoryItem[] }[] = [];
  for (const h of list) {
    const key = new Date(h.at).toDateString();
    const g = groups.find((x) => x.key === key) ?? (groups[groups.length] = { key, label: dayLabel(h.at), items: [] });
    g.items.push(h);
  }
  const open = (h: HistoryItem) => (h.type === 'query' ? go('/search', { q: h.query }) : h.type === 'route' ? openBuilt({ route: h.route, origin: h.origin, prof: h.prof }) : h.type === 'photo' ? (h.place ? openPlace(h.place) : go('/scan')) : openPlace(h.place));
  return (
    <main class="screen">
      <TopBar title={t('home.history')} flat />
      {list.length === 0 ? (
        <Empty text={t('lib.historyEmpty')}>
          <a class="btn ghost" href={href('/search')}><span>{t('lib.findPlace')}</span></a>
        </Empty>
      ) : (
        <>
          {groups.map((g) => (
          <section key={g.key} class="hist-group">
          <h2 class="hist-day">{g.label}</h2>
          <ul class="lib-list">
            {g.items.map((h) => (
              <li key={h.id}>
                <Row onClick={() => open(h)} lead={<HistoryThumb item={h} />}
                  title={h.type === 'query' ? `«${h.query}»` : h.type === 'route' ? h.title : h.type === 'photo' ? (h.place ? h.place.name : t('lib.photoNone')) : h.place.name}
                  side={<button type="button" class="ib" aria-label={t('lib.removeHistory')} onClick={() => del(h)}><Icon name="close" /></button>}>
                  {(h.type === 'place' || h.type === 'photo') && h.place?.hint && <small class="hint">{h.place.hint}</small>}
                  <small>{h.type === 'query' ? t('lib.query') : h.type === 'route' ? t('lib.routeMeta', { s: t('common.stops', { n: h.route.stops.length }) }) : h.type === 'photo' ? t('lib.photo') : kindLabel(h.place.kind)} · {fmtWhen(h.at)}</small>
                </Row>
              </li>
            ))}
          </ul>
          </section>
          ))}
          <ConfirmButton label={t('lib.clearAll')} ask={t('lib.clearAsk')} onConfirm={clearHistory} />
        </>
      )}
    </main>
  );
}

function HistoryThumb({ item }: { item: HistoryItem }) {
  if (item.type === 'place') return <Thumb photo={item.place.photo} kind={item.place.kind} />;
  return <Thumb icon={item.type === 'query' ? 'search' : item.type === 'route' ? 'route' : 'cam'} />;
}

export function RouteCard({ r, meta, onDelete }: { r: RouteRecord; meta?: string; onDelete?: () => void }) {
  const rt = r.route;
  return (
    <Row lead={<Thumb icon="route" />} title={r.title} onClick={() => openBuilt({ route: rt, origin: r.origin, prof: r.prof })}
      side={onDelete && <button type="button" class="ib" aria-label={t('lib.removeRoute')} onClick={onDelete}><Icon name="trash" /></button>}>
      <small>
        {[rt.totalMinutes != null ? `≈ ${fmtMin(rt.totalMinutes)}` : null, t('lib.stops', { n: routeSteps(rt).length }), rt.totalMeters != null ? fmtDist(rt.totalMeters) : null,
          r.prof.transport === 'car' ? t('common.byCar') : t('common.walking')].filter(Boolean).join(' · ')}
      </small>
      <small class="muted">{meta ?? fmtWhen(r.at)}</small>
    </Row>
  );
}

export function SavedScreen() {
  const tab = route.value.query.get('tab') === 'routes' ? 'routes' : 'places';
  const places = savedPlaces.value, routes = savedRoutes.value;
  void walks.value;
  return (
    <main class="screen">
      <TopBar title={t('home.saved')} flat />
      <div class="seg" role="tablist">
        <button role="tab" aria-selected={tab === 'places'} onClick={() => go('/saved', undefined, true)}>{t('lib.places', { n: places.length })}</button>
        <button role="tab" aria-selected={tab === 'routes'} onClick={() => go('/saved', { tab: 'routes' }, true)}>{t('lib.routes', { n: routes.length })}</button>
      </div>
      {tab === 'places' && (places.length === 0
        ? <Empty text={t('lib.placesEmpty')} />
        : (
          <ul class="lib-list">
            {places.map((s) => (
              <li key={s.place.id}>
                <PlaceCard place={s.place} meta={`${fmtWhen(s.at)}${hasCachedStory(s.place.id) ? t('lib.storySaved') : ''}`} onOpen={() => openPlace(s.place)} />
              </li>
            ))}
          </ul>
        ))}
      {tab === 'routes' && (routes.length === 0
        ? <Empty text={t('lib.routesEmpty')}>
            <a class="btn ghost" href={href('/route')}><span>{t('home.route')}</span></a>
          </Empty>
        : <ul class="lib-list">{routes.map((r) => <li key={r.id}><RouteCard r={r} onDelete={() => removeRoute(r.id)} /></li>)}</ul>)}
    </main>
  );
}
