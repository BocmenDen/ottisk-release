import type { StartArea } from '../api/types';
import { fmtMin, t } from '../i18n';
import { Row, Thumb } from '../ui/Row';

export function StartAreas({ areas, disabled, onPick }: { areas: StartArea[]; disabled: boolean; onPick: (area: StartArea) => void }) {
  return (
    <section class="lib-list" aria-label={t('route.startsTitle')}>
      <h2 class="h3">{t('route.startsTitle')}</h2>
      {areas.map((area) => (
        <Row key={area.title} lead={<Thumb icon="flag" />} title={area.title} disabled={disabled} onClick={() => onPick(area)}>
          <small>{t('route.startInfo', { n: area.count, walk: area.walkMinutes != null ? fmtMin(area.walkMinutes) : '—', car: area.carMinutes != null ? fmtMin(area.carMinutes) : '—' })}</small>
          {area.examples.length > 0 && <small class="muted">{area.examples.slice(0, 3).map((x) => x.name).join(', ')}</small>}
        </Row>
      ))}
    </section>
  );
}
