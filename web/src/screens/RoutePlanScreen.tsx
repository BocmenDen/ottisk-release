import { useEffect, useMemo, useRef, useState } from 'preact/hooks';
import type { Profile, SchemaField, StartArea } from '../api/types';
import { MAX_INCLUDE } from '../api/types';
import { fmtMin, t } from '../i18n';
import { estimateRoute, pointLocation } from '../lib/routeMath';
import { MustList } from '../route/MustList';
import { PickCard } from '../route/PickCard';
import { StartAreas } from '../route/StartAreas';
import { StartSheet } from '../route/StartSheet';
import { Seg, TimeField } from '../route/fields';
import { loadNearby, nearby } from '../state/nearby';
import { loadSchema, profile, schema } from '../state/profile';
import { buildRoute, busy, cancelRouteRequests, failure, openPlanScreen, plan, startAreas, suggest, togglePoint, type Plan, type Start } from '../state/routePlan';
import { routeSet } from '../state/routeset';
import { Icon } from '../ui/Icons';
import { Bubble, Ottis, preloadMood } from '../ui/Ottis';
import { PlaceMap, type MapPlace } from '../ui/PlaceMap';
import { ProfileField } from '../ui/ProfileField';
import { Row, Thumb } from '../ui/Row';
import { TopBar } from '../ui/TopBar';

const FIELDS: (keyof Profile)[] = ['transport', 'interests', 'timeBudgetMinutes'];
const same = (a: unknown, b: unknown) => JSON.stringify(a) === JSON.stringify(b);

export function RoutePlanScreen() {
  useState(openPlanScreen);
  useEffect(() => { loadSchema(); loadNearby(); preloadMood('route'); return cancelRouteRequests; }, []);
  const p = plan.value;
  const located = nearby.value.located;
  const [changes, setChanges] = useState<Partial<Profile>>(() => (p ? differences(p.prof) : {}));
  const [remember, setRemember] = useState(false);
  const [open, setOpen] = useState(!p);
  const [start, setStart] = useState<Start>(() => p?.start ?? { kind: 'me' });
  const [chooser, setChooser] = useState(false);
  void routeSet.value;

  const current = { ...profile.value, ...changes };

  const changed = FIELDS.some((k) => k !== 'timeBudgetMinutes' && k in changes && !same(changes[k], profile.value[k]));
  const fields = FIELDS.map((name) => schema.value?.fields.find((f) => f.name === name)).filter((f): f is SchemaField => !!f);
  const change = (patch: Partial<Profile>) => setChanges((old) => ({ ...old, ...patch }));

  const run = async (from: Start) => {
    const request = { start: from, changes, remember: remember && changed };
    if (await suggest(request)) setOpen(false);
    else if (from.kind === 'auto') setOpen(true);
  };
  const chooseStart = (next: Start) => { setStart(next); setChooser(false); if (next.kind === 'auto') run(next); };
  const startFrom = (area: StartArea) => { const next: Start = { kind: 'place', at: area.center, label: area.title }; setStart(next); run(next); };

  const working = busy.value;
  const error = failure.value;
  const areas = startAreas.value;
  const step2 = !!p && !open && p.result.points.length > 0;
  const showSettings = !p || open || p.result.points.length === 0;

  const message = p?.result.message ?? null;
  const longMessage = !!message && (message.length > 70 || message.includes(','));
  const say = working === 'starts' ? t('route.sayStarts') : working ? t('route.building')
    : error ? t('route.sayErr')
    : !p ? (areas.length ? t('route.sayEmpty') : current.interests.length ? t('route.sayPicked') : t('route.sayAsk'))
    : p.result.points.length === 0 ? t('route.sayEmpty')
    : message && !longMessage ? message : t('route.sayResult');

  const field = (name: keyof Profile) => fields.find((f) => f.name === name);
  const transport = field('transport');
  const interests = field('interests');

  return (
    <main class="screen route">
      <TopBar title={t('route.buildTitle')} flat />
      <p class="step-label">{step2 ? t('route.step2') : t('route.step1')}</p>

      <div class="route-ottis">
        <Ottis mood={working ? 'route' : error ? 'confused' : 'idle'} width={64} />
        <Bubble tail="side" class="route-bubble clamp2">{say}</Bubble>
      </div>
      {longMessage && p && <p class="ink-2 small route-msg">{message}</p>}

      {showSettings ? (
        <section class="plan">
          {!schema.value ? <p class="muted">{t('common.loadingSettings')}</p> : (
            <>
              <Row lead={<Thumb icon="loc" />} title={startLabel(start, !!located?.real)} onClick={() => setChooser(true)} popup>
                <small>{t('route.from')}</small>
              </Row>
              <MustList />
              <Seg label={t('route.transport')} options={transport && 'options' in transport ? transport.options : []} value={current.transport}
                icon={(v) => (v === 'car' ? 'car' : 'walk')} onChange={(v) => change({ transport: v as Profile['transport'] })} />
              {interests && <ProfileField f={interests} value={current.interests} onChange={(v) => change({ interests: v } as Partial<Profile>)} />}
              <TimeField f={field('timeBudgetMinutes')} value={current.timeBudgetMinutes} onChange={(v) => change({ timeBudgetMinutes: v })} />
              {error && !working && <p class="plan-err">{error.text}</p>}
              <label class={`tune-remember quiet${changed ? '' : ' off'}`}>
                <input type="checkbox" checked={remember} disabled={!changed} onChange={(e) => setRemember(e.currentTarget.checked)} />
                {t('common.rememberAll')}
              </label>
              <button class="btn" disabled={!!working} onClick={() => (error && !working ? error.retry() : run(start))}>
                <span>{working ? t('route.building') : p ? t('route.again') : t('route.suggest')}</span><Icon name="arrow" />
              </button>
              {working === 'suggest' && <WaitNote text={t('route.waitSuggest')} />}
              {areas.length > 0 && <StartAreas areas={areas} disabled={!!working} onPick={startFrom} />}
            </>
          )}
        </section>
      ) : (
        <Row lead={<Thumb icon="sliders" />} title={summary(fields, p.prof, startLabel(p.start ?? start, !!located?.real))} onClick={() => setOpen(true)}>
          <small class="accent">{t('route.change')}</small>
        </Row>
      )}
      {step2 && error && !working && <button class="btn ghost" onClick={error.retry}><span>{t('common.retry')}</span></button>}

      {working === 'suggest' && !p && <div class="route-skel" aria-busy="true"><i /><i /><i /></div>}

      {step2 && <Suggestions plan={p} />}

      {chooser && <StartSheet me={located?.real ? located.at : null} cur={start} onPick={chooseStart} onClose={() => setChooser(false)} />}
    </main>
  );
}

function Suggestions({ plan: p }: { plan: Plan }) {
  const [focus, setFocus] = useState<string | null>(null);
  const list = useRef<HTMLOListElement>(null);
  useEffect(() => setFocus(null), [p.result]);

  const picked = p.result.points.filter((x) => p.picked.includes(x.place.id));
  const estimate = useMemo(() => withServerTotal(p, estimateRoute(p.origin, picked, p.prof)), [p]);
  const numberOf = (id: string) => estimate.order.findIndex((x) => x.place.id === id) + 1;

  const places: MapPlace[] = useMemo(() => p.result.points.filter((x) => pointLocation(x)).map((x) => ({
    id: x.place.id, kind: x.place.kind, lat: x.place.lat!, lon: x.place.lon!, name: x.place.name,
    badge: numberOf(x.place.id) ? String(numberOf(x.place.id)) : null,
  })), [p]);
  const origin: [number, number] = [p.origin.lat, p.origin.lon];

  const showCard = (id: string) => {
    setFocus(id);
    list.current?.querySelector(`[data-id="${CSS.escape(id)}"]`)?.scrollIntoView({ behavior: 'smooth', block: 'center' });
  };

  return (
    <>
      <PlaceMap class="route-map" interactive cluster places={places} me={null} fitTo={[origin, ...places.map((m) => [m.lat, m.lon] as [number, number])]}
        selectedId={focus} onSelect={showCard} />
      <ol class="pick-list" ref={list}>
        {p.result.points.map((x) => (
          <PickCard key={x.place.id} point={x} picked={p.picked.includes(x.place.id)} number={numberOf(x.place.id)}
            focused={focus === x.place.id} full={p.picked.length >= MAX_INCLUDE} onToggle={() => togglePoint(x.place.id)} />
        ))}
      </ol>
      {p.result.warnings.length > 0 && <p class="muted small">{p.result.warnings.join(' ')}</p>}

      <footer class="route-foot">
        {busy.value === 'route' ? <WaitNote text={t('route.waitBuild')} /> : <p>
          <b>≈ {fmtMin(estimate.minutes)} · {t('common.places', { n: picked.length })}</b>
          {estimate.minutes > p.prof.timeBudgetMinutes * 1.15 && <small class="warn">{t('route.longer', { t: fmtMin(p.prof.timeBudgetMinutes) })}</small>}
          {p.picked.length >= MAX_INCLUDE && <small class="warn">{t('route.maxPoints', { n: MAX_INCLUDE })}</small>}
        </p>}
        <button class="btn" disabled={!picked.length || !!busy.value} onClick={() => buildRoute(estimate)}><span>{t('route.build')}</span><Icon name="arrow" /></button>
      </footer>
    </>
  );
}

function WaitNote({ text }: { text: string }) {
  return <p class="wait-note" role="status"><i class="map-spin inline" />{text}</p>;
}

function withServerTotal(p: Plan, estimate: ReturnType<typeof estimateRoute>) {
  const server = p.result.estimate;
  const preselected = p.result.points.filter((x) => x.preselected);
  const untouched = p.picked.length === preselected.length && preselected.every((x) => p.picked.includes(x.place.id));
  return server && untouched ? { ...estimate, minutes: server.totalMinutes } : estimate;
}

function startLabel(start: Start, hasLocation: boolean): string {
  if (start.kind === 'me') return hasLocation ? t('route.fromMe') : t('route.fromCenter');
  if (start.kind === 'auto') return t('route.fromAuto');
  return start.label ?? t('route.fromPin');
}

function differences(prof: Profile): Partial<Profile> {
  const out: Record<string, unknown> = {};
  for (const k of FIELDS) if (!same(prof[k], profile.value[k])) out[k] = prof[k];
  return out as Partial<Profile>;
}

function summary(fields: SchemaField[], p: Profile, from: string): string {
  const label = (name: keyof Profile, value: string) => {
    const f = fields.find((x) => x.name === name);
    return f && 'options' in f ? f.options.find((o) => o.value === value)?.label ?? value : value;
  };
  const interests = p.interests.map((i) => label('interests', i)).join(', ') || t('route.anything');
  return [from, label('transport', p.transport), interests, fmtMin(p.timeBudgetMinutes)].join(' · ');
}
