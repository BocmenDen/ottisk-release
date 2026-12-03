import { useState } from 'preact/hooks';
import type { Photo } from '../api/types';
import { openViewer } from './Viewer';
import { t } from '../i18n';

export function Gallery({ title, photos }: { title: string | null; photos: Photo[] }) {
  const [bad, setBad] = useState<string[]>([]);
  const list = photos.filter((p) => !bad.includes(p.url));
  if (!list.length) return null;
  return (
    <section class="gal">
      {title && <h3 class="h3 gal-title">{title}</h3>}
      <ul class="gal-strip">
        {list.map((p, i) => (
          <li key={p.url} class="gal-item">
            <button type="button" class="shot gal-shot" aria-label={p.caption ?? t('viewer.open')} onClick={() => openViewer(list, i)}>
              <img src={p.thumb ?? p.url} alt={p.caption ?? ''} loading="lazy" decoding="async" width={p.width ?? undefined} height={p.height ?? undefined}
                onError={() => setBad((b) => [...b, p.url])} />
            </button>
            {p.caption && <span class="gal-cap">{p.caption}</span>}
          </li>
        ))}
      </ul>
      {list.length > 3 && <small class="muted gal-count">{t('viewer.count', { n: list.length })}</small>}
    </section>
  );
}
