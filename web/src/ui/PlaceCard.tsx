import type { ComponentChildren } from 'preact';
import type { Place } from '../api/types';
import { Row, Thumb } from './Row';
import { kindLabel } from './kinds';
import { SaveButton } from './Actions';
import { t } from '../i18n';

export function PlaceCard({ place, meta, onOpen, side }: { place: Place; meta?: string | null; onOpen: () => void; side?: ComponentChildren }) {
  return (
    <Row lead={<Thumb photo={place.photo} kind={place.kind} />} title={place.name} onClick={onOpen} label={t('common.placeStory', { name: place.name })}
      side={side ?? <SaveButton place={place} />}>
      {place.hint && <small class="hint">{place.hint}</small>}
      <small>{[kindLabel(place.kind), meta].filter(Boolean).join(' · ')}</small>
    </Row>
  );
}
