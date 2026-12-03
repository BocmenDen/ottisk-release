import { t } from '../i18n';
import { removeFromRouteSet, routeSet } from '../state/routeset';
import { Icon } from '../ui/Icons';

export function MustList() {
  const list = routeSet.value;
  if (!list.length) return null;
  return (
    <fieldset class="field must">
      <legend class="h3">{t('route.mustTitle', { n: list.length })}</legend>
      <div class="chips">
        {list.map((x) => (
          <button key={x.id} type="button" class="chip on" onClick={() => removeFromRouteSet(x.id)} aria-label={t('route.mustRemove', { name: x.name })}>
            {x.name}<Icon name="close" />
          </button>
        ))}
      </div>
    </fieldset>
  );
}
