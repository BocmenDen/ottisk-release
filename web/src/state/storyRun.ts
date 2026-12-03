import { useEffect, useRef, useState } from 'preact/hooks';
import type { Photo, Place, Profile, ProgressStage, Story } from '../api/types';
import { errorText } from '../api/client';
import { applyStoryEvent, emptyDraft, type StoryDraft } from '../api/story';
import { addDiscovery, addPlaceVisit, cachedStory, placeFromObject, type CachedStory } from './library';
import { rememberPlaces } from './places';
import { markSeen } from './profile';
import { storyJob, watchStory } from './stories';

export interface StoryRun {
  draft: StoryDraft;
  essence: string | null;
  cover: Photo | null;

  texts: Partial<Record<ProgressStage, string>>;
}

const emptyRun = (): StoryRun => ({ draft: emptyDraft(), essence: null, cover: null, texts: {} });

const runOfCached = (cached: CachedStory): StoryRun => ({
  draft: { object: cached.story.object, blocks: cached.story.blocks, map: cached.story.map, story: cached.story, progress: null, done: true },
  essence: cached.essence, cover: cached.cover, texts: {},
});

export function useStoryRun(id: string, place: Place | null | undefined, initial: Profile) {

  const [found] = useState(() => ({ cached: cachedStory(id), job: storyJob(id) }));
  const [profile, setProfile] = useState<Profile>(found.cached?.prof ?? found.job?.prof ?? initial);
  const [useCache, setUseCache] = useState(!!found.cached);
  const [cachedAt, setCachedAt] = useState<string | null>(null);
  const [run, setRun] = useState<StoryRun>(emptyRun);
  const [error, setError] = useState<{ code: string; text: string } | null>(null);
  const [attempt, setAttempt] = useState(0);
  const fresh = useRef(false);

  useEffect(() => { if (place) addPlaceVisit(place); }, []);

  const finished = (story: Story, cover: Photo | null) => {
    markSeen([story.object.id], story.facts.map((fact) => fact.id));
    addDiscovery(place ?? placeFromObject({ ...story.object, id }, { photo: cover?.url ?? null }));
  };

  useEffect(() => {
    if (useCache) {
      const cached = cachedStory(id);
      if (cached) {
        setRun(runOfCached(cached));
        setCachedAt(cached.at);
        setError(null);
        finished(cached.story, cached.cover);
        return;
      }
    }
    setCachedAt(null);
    let latest = emptyRun();
    setRun(latest);
    setError(null);
    const stop = watchStory(id, profile, (event) => {
      const next: StoryRun = { ...latest, draft: applyStoryEvent(latest.draft, event) };
      if (event.type === 'progress') next.texts = { ...latest.texts, [event.stage]: event.text };
      if (event.type === 'object') {
        next.essence = event.essence ?? event.object.essence ?? latest.essence;
        next.cover = event.cover ?? event.object.cover ?? latest.cover;
        markSeen([event.object.id]);
        if (!place) addPlaceVisit(placeFromObject({ ...event.object, id }, { photo: next.cover?.url ?? null }));
      }
      if (event.type === 'done') {
        next.essence = event.story.essence ?? next.essence;
        next.cover = event.story.cover ?? next.cover;
        rememberPlaces(event.story.map?.points.map((point) => point.place) ?? []);
        finished(event.story, next.cover);
      }
      latest = next;
      setRun(next);
    }, (failure) => {
      if (failure && failure.code !== 'aborted') setError({ code: failure.code, text: errorText(failure) });
    }, fresh.current);
    fresh.current = false;
    return stop;
  }, [profile, attempt, useCache]);

  return {
    run, error, cachedAt, profile,
    retry: () => setAttempt((n) => n + 1),

    refresh: () => { fresh.current = true; setUseCache(false); setAttempt((n) => n + 1); },

    retell: (next: Profile) => {
      if (JSON.stringify(next) === JSON.stringify(profile)) return false;
      setUseCache(false);
      setProfile(next);
      return true;
    },
  };
}
