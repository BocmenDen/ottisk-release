import { useState } from 'preact/hooks';
import type { LatLon } from '../api/types';
import { NOVGOROD } from '../lib/geo';
import { debugPlace } from '../state/scan';
import { Icon } from '../ui/Icons';
import { PlaceMap } from '../ui/PlaceMap';
import { Row, Thumb } from '../ui/Row';
import { Sheet } from '../ui/Sheet';

const PLACES = [
  { name: 'Кремль', at: { lat: 58.5215, lon: 31.2755 } },
  { name: 'Витославлицы', at: { lat: 58.4906, lon: 31.2808 } },
  { name: 'Ярославово дворище', at: { lat: 58.5178, lon: 31.2846 } },
];

export function DebugPlaceButton() {
  const [open, setOpen] = useState(false);
  return (
    <>
      <button type="button" class="btn ghost sm debug-place" onClick={() => setOpen(true)}>{debugPlace.value ? 'Место ✓' : 'Место'}</button>
      {open && <PlaceSheet onClose={() => setOpen(false)} />}
    </>
  );
}

function PlaceSheet({ onClose }: { onClose: () => void }) {
  const [pin, setPin] = useState<LatLon | null>(null);
  const [map, setMap] = useState(false);
  const choose = (place: typeof debugPlace.value) => { debugPlace.value = place; onClose(); };
  return (
    <Sheet label={"Место для отладки"} onClose={onClose}>
      <header class="tune-head">
        <h2 class="h2">{debugPlace.value ? `Место: ${debugPlace.value.name}` : 'Место: моя геопозиция'}</h2>
        <button class="ib" aria-label="Закрыть" onClick={onClose}><Icon name="close" /></button>
      </header>
      <div class="tune-body">
        {map ? (
          <>
            <PlaceMap class="pin-map" interactive autoFit={false} initial={{ ...(pin ?? NOVGOROD), zoom: 14 }} places={[]} me={null} pin={pin} onMapClick={setPin} />
            <button class="btn" disabled={!pin} onClick={() => pin && choose({ name: 'точка на карте', at: pin })}>Взять эту точку</button>
          </>
        ) : (
          <>
            <Row on={!debugPlace.value} lead={<Thumb icon="loc" />} title="Моя геопозиция" onClick={() => choose(null)} />
            {PLACES.map((p) => <Row key={p.name} on={debugPlace.value?.name === p.name} lead={<Thumb icon="flag" />} title={p.name} onClick={() => choose(p)} />)}
            <Row lead={<Thumb icon="map" />} title="Точка на карте" onClick={() => setMap(true)} />
          </>
        )}
      </div>
    </Sheet>
  );
}
