import { useEffect, useState } from 'preact/hooks';
import { t } from '../i18n';
import { darkTheme } from '../state/theme';
import type { MapProps } from './mapTypes';
import { Ottis } from './Ottis';
import { YandexMap } from './maps/YandexMap';
import { loadYandex, yandexReady } from './maps/yandex';

export type { MapPlace, MapView } from './mapTypes';

export function PlaceMap(p: MapProps) {
  const [status, setStatus] = useState<'wait' | 'ready' | 'failed'>(yandexReady() ? 'ready' : 'wait');
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    if (status === 'ready') return;
    let alive = true;
    setStatus('wait');
    loadYandex().then((ok) => { if (alive) setStatus(ok ? 'ready' : 'failed'); });
    return () => { alive = false; };
  }, [attempt]);

  if (status === 'ready') return <YandexMap key={darkTheme.value ? 'dark' : 'light'} {...p} />;

  const retry = (e: Event) => { e.preventDefault(); e.stopPropagation(); setAttempt((n) => n + 1); };
  return (
    <div class={`${p.class ?? ''} map-wait`} aria-busy={status === 'wait'}>
      {status === 'wait' ? <Ottis mood="route" width={64} /> : (
        <div class="map-failed" role="status">
          <p>{t('map.failed')}</p>
          <button type="button" class="btn ghost sm" onClick={retry}>{t('common.retry')}</button>
        </div>
      )}
    </div>
  );
}
