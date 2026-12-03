import type { Profile, Route } from '../api/types';
import { fmtDist, fmtMin, t } from '../i18n';
import { routeSteps, stopPlaces, type RouteStep } from '../lib/routeMath';
import { Row, Thumb } from '../ui/Row';

export function StopList({ route, transport, onOpen }: { route: Route; transport: Profile['transport']; onOpen: (id: string) => void }) {
  const steps = routeSteps(route);
  const how = transport === 'car' ? t('common.byCar') : t('common.walking');
  const row = (step: RouteStep, inside: boolean) => (
    <Row lead={<span class="numbered"><Thumb photo={step.place.photo} kind={step.place.kind} /><b class="stop-n">{step.order}</b></span>}
      title={step.place.name} onClick={() => onOpen(step.place.id)}>
      <small>
        {step.minutes != null ? <span class="nw">≈ {fmtMin(step.minutes)} {inside ? t('common.walking') : how}{step.meters != null ? ` · ${fmtDist(step.meters)}` : ''}</span> : <span class="nw">{t('route.noRoad')}</span>}{' '}
        <span class="nw">{t('route.visitRow', { t: fmtMin(step.visitMinutes) })}</span>
      </small>
    </Row>
  );
  return (
    <ol class="lib-list rlist">
      {route.stops.map((stop) => {
        const own = steps.filter((step) => step.stop === stop);
        if (stopPlaces(stop).length < 2) return own.map((step) => <li key={step.place.id}>{row(step, false)}</li>);
        return (
          <li key={stop.order} class="complex">
            <h3 class="h3">{stop.name}</h3>
            <ol class="lib-list">{own.map((step, k) => <li key={step.place.id}>{row(step, k > 0)}</li>)}</ol>
          </li>
        );
      })}
    </ol>
  );
}
