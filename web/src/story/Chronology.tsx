import { useState } from 'preact/hooks';
import type { Photo, TimelineItem } from '../api/types';
import { t } from '../i18n';
import { dash } from '../lib/text';
import { MarkTag, Rich } from './bits';
import { openViewer } from './Viewer';

function Shot({ p }: { p: Photo }) {
  const [broken, setBroken] = useState(false);
  if (broken) return null;
  return (
    <button type="button" class="shot chron-shot" aria-label={p.caption ?? t('viewer.open')} onClick={() => openViewer([p])}>
      <img src={p.thumb ?? p.url} alt={p.caption ?? ''} loading="lazy" decoding="async" onError={() => setBroken(true)} />
    </button>
  );
}

export function Chronology({ items }: { items: TimelineItem[] }) {
  return (
    <ol class="f-timeline big">
      {items.map((x, k) => (
        <li key={k}><time>{dash(x.date)}</time><div><Rich text={x.text} /><MarkTag mark={x.mark} />{x.photo && <Shot key={x.photo.url} p={x.photo} />}</div></li>
      ))}
    </ol>
  );
}
