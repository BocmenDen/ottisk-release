import { t } from '../i18n';
import { go } from '../lib/router';
import { routeSteps } from '../lib/routeMath';
import { rememberPlaces } from '../state/places';
import { built } from '../state/routePlan';
import { walk } from '../state/walk';
import { Icon } from '../ui/Icons';

export function routeAround(placeId: string) {
  const walking = walk.value;
  const route = [walking?.route, built.value?.route].find((r) => r && routeSteps(r).some((s) => s.place.id === placeId));
  if (!route) return null;
  const steps = routeSteps(route);
  const next = steps[steps.findIndex((s) => s.place.id === placeId) + 1]?.place ?? null;
  return { next, walking: route === walking?.route };
}

export function NextStop({ next, walking }: { next: ReturnType<typeof routeSteps>[number]['place'] | null; walking: boolean }) {
  const open = () => {
    if (!next) return go(walking ? '/walk' : '/route/built');
    rememberPlaces([next]);
    go(`/place/${encodeURIComponent(next.id)}`, walking ? { route: '1', auto: '1' } : { route: '1' });
  };
  return (
    <button type="button" class="btn next-stop" onClick={open}>
      <span>{next ? t('story.nextStop', { name: next.name }) : t('story.finishRoute')}</span><Icon name={next ? 'arrow' : 'flag'} />
    </button>
  );
}
