import { signal } from '@preact/signals';
import type { Profile, ProfileSchema, Seen } from '../api/types';
import { api } from '../api/client';
import { store } from '../lib/storage';
import { upgradeInterests, upgradeSchema } from '../lib/profileUpgrade';

const K_PROFILE = 'ottisk.profile.v1';
const K_SEEN = 'ottisk.seen.v1';
const K_SCHEMA = 'ottisk.profileSchema.v1';
const MAX_SEEN = 500;

export const DEFAULT_PROFILE: Profile = {
  interests: [], style: 'guide', depth: 'medium', withChild: false, transport: 'walk', timeBudgetMinutes: 60, language: 'ru',
};

function sanitize(p: Partial<Profile> | null): Profile {
  const v: Profile & { museums?: boolean } = { ...DEFAULT_PROFILE, ...(p ?? {}) };
  v.interests = upgradeInterests(v.interests ?? [], v.museums === true);
  delete v.museums;
  v.withChild = false;
  v.timeBudgetMinutes = Math.min(600, Math.max(15, Math.round(v.timeBudgetMinutes)));
  if ((v.transport as string) === 'bike') v.transport = 'walk';
  return v;
}

const firstLanguage = (): Profile['language'] => ((navigator.language || '').toLowerCase().startsWith('en') ? 'en' : 'ru');
export const profile = signal<Profile>(sanitize(store.get<Profile>(K_PROFILE) ?? { language: firstLanguage() }));

export const LANG_EVENT = 'ottisk:language';
export const seen = signal<Seen>(store.get<Seen>(K_SEEN) ?? { objectIds: [], factIds: [] });

const schemaKey = (l: string) => (l === 'ru' ? K_SCHEMA : `${K_SCHEMA}.${l}`);
const cachedSchema = (language: Profile['language']) => {
  const cached = store.get<ProfileSchema>(schemaKey(language));
  return cached && upgradeSchema(cached, language);
};
export const schema = signal<ProfileSchema | null>(cachedSchema(profile.value.language));

export function saveProfile(patch: Partial<Profile>): void {
  const before = profile.value.language;
  profile.value = sanitize({ ...profile.value, ...patch });
  store.set(K_PROFILE, profile.value);
  if (profile.value.language !== before) {
    schema.value = cachedSchema(profile.value.language);
    loadSchema();
    window.dispatchEvent(new Event(LANG_EVENT));
  }
}

export const withOverride = (patch: Partial<Profile>): Profile => sanitize({ ...profile.value, ...patch });

const push = (list: string[], ids: string[]) => [...list.filter((x) => !ids.includes(x)), ...ids].slice(-MAX_SEEN);

export function markSeen(objectIds: string[] = [], factIds: string[] = []): void {
  seen.value = { objectIds: push(seen.value.objectIds, objectIds), factIds: push(seen.value.factIds, factIds) };
  store.set(K_SEEN, seen.value);
}

function reconcile(s: ProfileSchema): void {
  const patch: Record<string, unknown> = {};
  for (const f of s.fields) {
    if (f.type !== 'select' || !('options' in f)) continue;
    const cur = (profile.value as unknown as Record<string, unknown>)[f.name];
    const ok = f.options.some((o) => o.value === cur);
    if (!ok && f.options.length) {
      const def = (DEFAULT_PROFILE as unknown as Record<string, unknown>)[f.name];
      patch[f.name] = f.options.some((o) => o.value === def) ? def : f.options[0].value;
    }
  }
  if (Object.keys(patch).length) { profile.value = sanitize({ ...profile.value, ...patch }); store.set(K_PROFILE, profile.value); }
}

export async function loadSchema(): Promise<ProfileSchema | null> {
  const lang = profile.value.language;
  try {
    const s = upgradeSchema(await api.profileSchema(lang), lang);
    if (profile.value.language !== lang) return schema.value;
    schema.value = s;
    store.set(schemaKey(lang), s);
    reconcile(s);
  } catch {   }
  return schema.value;
}

export function resetProfile(): void {
  profile.value = { ...DEFAULT_PROFILE };
  seen.value = { objectIds: [], factIds: [] };
  store.remove(K_PROFILE);
  store.remove(K_SEEN);
}
