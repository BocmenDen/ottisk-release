import type { SuggestPoint } from '../api/types';
import { fmtMin, t } from '../i18n';
import { href } from '../lib/router';
import { SaveButton } from '../ui/Actions';
import { Icon } from '../ui/Icons';
import { kindLabel } from '../ui/kinds';
import { Row, Thumb } from '../ui/Row';

interface Props {
  point: SuggestPoint;
  picked: boolean;

  number: number;
  focused: boolean;

  full: boolean;
  onToggle: () => void;
}

export function PickCard({ point, picked, number, focused, full, onToggle }: Props) {
  const place = point.place;
  return (
    <li data-id={place.id} class={`pick${picked ? ' on' : ''}${focused ? ' focus' : ''}`}>
      <Row lead={<Thumb photo={place.photo} kind={place.kind} />} title={place.name} onClick={onToggle} pressed={picked} disabled={!picked && full}
        end={<span class="pick-box" aria-hidden="true">{picked && (number > 0 ? <b>{number}</b> : <Icon name="check" />)}</span>}>
        <small><span class={`tier t${point.level}`}>{t(`route.tier${point.level}`)}</span> · {t('route.visit', { t: fmtMin(point.visitMinutes) })}</small>
        {point.reason && <small>{point.reason}</small>}
      </Row>
      <div class="pick-foot">
        <span class="pick-kind">{kindLabel(place.kind)}</span>
        <a class="btn quiet sm" href={href(`/place/${encodeURIComponent(place.id)}`)} aria-label={t('common.placeStory', { name: place.name })}>{t('route.more')}</a>
        <SaveButton place={place} />
      </div>
    </li>
  );
}
