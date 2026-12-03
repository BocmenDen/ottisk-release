import { useLayoutEffect, useMemo, useRef, useState } from 'preact/hooks';
import type { MapPoint, Profile, Story } from '../api/types';
import { share } from '../lib/share';
import { fmtWhen, isSaved, knownPlace, placeFromObject } from '../state/library';
import { useStoryRun } from '../state/storyRun';
import { SaveButton } from '../ui/Actions';
import { go, href, route, back } from '../lib/router';
import { distanceM } from '../lib/geo';
import { keepReadingPlace } from '../lib/keepPlace';
import { storyPhotos } from '../lib/storyPhotos';
import { nearby } from '../state/nearby';
import { placeById, rememberPlaces } from '../state/places';
import { profile } from '../state/profile';
import { walk } from '../state/walk';
import { Icon } from '../ui/Icons';
import { Bubble, Ottis } from '../ui/Ottis';
import { TuneSheet } from '../ui/TuneSheet';
import { NextStop, routeAround } from '../route/NextStop';
import { BlockView } from '../story/BlockView';
import { PhotoTimeline } from '../story/PhotoTimeline';
import { Chronology } from '../story/Chronology';
import { HoursView, MarkTag, PhotoView, Rich } from '../story/bits';
import { NextMap, ProgressHero, ProgressInline, StoryHeader } from '../story/parts';
import { lang, t } from '../i18n';

const TUNE_FIELDS: (keyof Profile)[] = ['style', 'depth', 'interests'];

export function StoryScreen() {
  const id = route.value.parts[1] ?? '';
  return <StoryFor key={id} id={id} />;
}

const object_address = (o: { address: string | null } | null, p: { address: string | null } | null) => o?.address ?? p?.address ?? null;

function StoryFor({ id }: { id: string }) {
  const place = placeById(id) ?? knownPlace(id);

  const initial = route.value.query.get('auto') === '1' ? walk.value?.prof ?? profile.value : profile.value;
  const { run, error: err, cachedAt: cacheAt, retry, refresh, retell } = useStoryRun(id, place, initial);
  const [tuning, setTuning] = useState(false);
  const [tab, setTab] = useState('overview');

  const d = run.draft;

  const inRoute = route.value.query.get('route') === '1' ? routeAround(id) : null;
  const story: Story | null = d.story;
  const at = nearby.value.located?.at;
  const lat = d.object?.lat ?? place?.lat, lon = d.object?.lon ?? place?.lon;
  const meters = at && lat != null && lon != null ? distanceM(at, { lat, lon }) : null;
  const started = d.object !== null || d.blocks.length > 0;
  const generating = !d.done && !err;

  const shots = d.blocks.flatMap((b) => b.extras).find((e) => e.type === 'photo_timeline');

  const photos = storyPhotos(run.cover, d.blocks, story?.gallery);
  const tabs = useMemo(() => {
    const list = [{ id: 'overview', label: t('story.overview') }];
    const interests = [...new Set(d.blocks.map((b) => b.forYou).filter(Boolean) as string[])];
    interests.forEach((l) => list.push({ id: `fy:${l}`, label: l }));
    if (story?.timeline.length || shots) list.push({ id: 'timeline', label: t('story.timeline') });
    if (photos.length) list.push({ id: 'photos', label: t('story.photos') });
    return list;
  }, [d.blocks, story, photos.length, lang.value]);

  const blocks = tab.startsWith('fy:') ? d.blocks.filter((b) => b.forYou === tab.slice(3)) : d.blocks;

  const pageRef = useRef<HTMLElement>(null);
  const tabsRef = useRef<HTMLElement>(null);

  useLayoutEffect(() => keepReadingPlace(pageRef.current!), [tab]);

  const openTab = (id: string) => {
    const start = tabsRef.current?.previousElementSibling?.getBoundingClientRect().bottom;
    if (start != null && start < 0) window.scrollBy({ top: start, behavior: 'instant' });
    setTab(id);
  };
  const savePlace = place ?? (d.object ? placeFromObject({ ...d.object, id }, { photo: run.cover?.url ?? null }) : null);
  const openNext = (p: MapPoint) => { rememberPlaces([p.place]); go(`/place/${encodeURIComponent(p.place.id)}`); };

  return (
    <>
      <main class="screen story" ref={pageRef}>
        <header class="bar flat">
          <button class="ib" aria-label={t('common.back')} onClick={() => back()}><Icon name="back" /></button>
          <h1>{t('story.title')}</h1>
          <span class="bar-actions">
            <button class="ib" aria-label={t('common.share')} onClick={() => share(`${savePlace?.name ?? t('story.title')} — ${t('app.title').split(' — ')[0]}`, href(`/place/${encodeURIComponent(id)}`))}><Icon name="share" /></button>
            <SaveButton place={savePlace} />
          </span>
        </header>

        {cacheAt && !generating && (
          <p class="cache-note">
            <span>{savePlace && isSaved(savePlace.id) ? t('story.savedStory') : t('story.readyStory')} · {fmtWhen(cacheAt)}</span>
            <button type="button" class="btn quiet sm" onClick={refresh}><Icon name="refresh" />{t('story.refresh')}</button>
          </p>
        )}

        {started && (
          <StoryHeader object={d.object} place={place} essence={run.essence} cover={run.cover} meters={meters} compact={generating && d.blocks.length === 0} />
        )}

        {started && !generating && (
          <button type="button" class="btn quiet sm" onClick={() => setTuning(true)}>{t('story.retell')}</button>
        )}

        { }
        {generating && d.blocks.length === 0 && <ProgressHero p={d.progress} name={started ? null : place?.name ?? null} texts={run.texts} />}
        {generating && d.blocks.length === 0 && (
          <>
            {place?.hours && <HoursView hours={place.hours} />}
            {object_address(d.object, place) && <p class="ink-2 small">{object_address(d.object, place)}</p>}
            <div class="block skeleton" aria-busy="true"><i /><i /><i /></div>
          </>
        )}
        {generating && d.blocks.length > 0 && d.progress && <ProgressInline p={d.progress} />}

        {err && (
          <div class="state story-error">
            <Bubble delay={0}>{started ? t('story.partial', { err: err.text }) : err.text}</Bubble>
            <Ottis mood="confused" width={84} />
            {err.code !== 'provider_not_configured' && <button class="btn" onClick={retry}><span>{t('common.retry')}</span><Icon name="arrow" /></button>}
          </div>
        )}

        {started && (
          <>
            {story?.sparse && (
              <aside class="sparse-note">
                <p>{t('story.sparse')}</p>
                <button type="button" class="btn ghost sm" onClick={() => go('/map', place ? { p: place.id } : undefined)}><span>{t('story.sparseNear')}</span></button>
              </aside>
            )}
            {tabs.length > 1 && (
              <nav class="tabs" role="tablist" ref={tabsRef}>
                {tabs.map((x) => <button key={x.id} role="tab" aria-selected={tab === x.id} onClick={() => openTab(x.id)}>{x.label}</button>)}
              </nav>
            )}

            {(tab === 'overview' || tab.startsWith('fy:')) && (
              <>
                {blocks.map((b) => <BlockView key={b.id} block={b} />)}
                {tab === 'overview' && generating && d.blocks.length > 0 && <div class="block skeleton" aria-busy="true"><i /><i /><i /></div>}
                { }
                {tab === 'overview' && shots?.type === 'photo_timeline' && <PhotoTimeline title={shots.title ?? null} items={shots.items} />}
                {tab === 'overview' && story && story.facts.length > 0 && (
                  <section class="facts">
                    <h2 class="h2">{t('story.facts')}</h2>
                    <ul>{story.facts.map((f) => <li key={f.id}><Rich text={f.text} /><MarkTag mark={f.mark} /></li>)}</ul>
                  </section>
                )}
              </>
            )}

            {tab === 'timeline' && (
              <>
                {shots?.type === 'photo_timeline' && <PhotoTimeline big title={shots.title ?? null} items={shots.items} />}
                {story && story.timeline.length > 0 && <Chronology items={story.timeline} />}
              </>
            )}

            {tab === 'photos' && (
              <div class="gallery">{photos.map((p) => <PhotoView key={p.url} photo={p} />)}</div>
            )}

            {tab === 'overview' && place?.hours && d.blocks.length > 0 && <HoursView hours={place.hours} />}
            {!inRoute && tab === 'overview' && d.map && d.map.points.length > 0 && <NextMap map={d.map} onOpen={openNext} />}

            {inRoute && <NextStop next={inRoute.next} walking={inRoute.walking} />}
          </>
        )}

        {tuning && (
          <TuneSheet fields={TUNE_FIELDS} title={t('story.tuneTitle')} action={t('story.tell')}
            onGo={(p) => { setTuning(false); if (retell(p)) setTab('overview'); }}
            onClose={() => setTuning(false)} />
        )}
      </main>
    </>
  );
}
