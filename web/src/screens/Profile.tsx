import { useEffect } from 'preact/hooks';
import type { Profile as P } from '../api/types';
import { isMock } from '../api/mock';
import { href, route } from '../lib/router';
import { loadSchema, profile, resetProfile, saveProfile, schema, seen } from '../state/profile';
import { discoveries, fmtWhen, resetLibrary, savedPlaces, savedRoutes, walks } from '../state/library';
import { endWalk } from '../state/walk';
import { install, installEvent, installed } from '../state/pwa';
import { setTheme, themeChoice } from '../state/theme';
import { ConfirmButton } from '../ui/Actions';
import { Icon } from '../ui/Icons';
import { Ottis } from '../ui/Ottis';
import { PlaceCard } from '../ui/PlaceCard';
import { ProfileField } from '../ui/ProfileField';
import { TopBar } from '../ui/TopBar';
import { NovgorodSketch } from '../ui/Sketch';
import { toast } from '../ui/Toast';
import { openPlace, RouteCard } from './LibraryScreens';
import { t } from '../i18n';
import { routeSteps } from '../lib/routeMath';

const show = (id: string) => document.getElementById(id)?.scrollIntoView({ behavior: 'smooth', block: 'start' });

export function Profile() {
  useEffect(() => { loadSchema(); }, []);
  const sc = schema.value;

  const part = route.value.query.get('tab');
  useEffect(() => { if (part) show(part); }, [part]);
  const nSaved = savedPlaces.value.length + savedRoutes.value.length;

  return (
    <main class="screen profile">
      <TopBar title={t('profile.title')} flat />
      <section class="card profile-head">
        <Ottis width={64} />
        <div>
          <b class="h3">{t('profile.guest')}</b>
          <p class="ink-2 small">{t('profile.local')}</p>
        </div>
      </section>

      <div class="stats">
        <button class="stat" onClick={() => show('finds')}><b>{seen.value.objectIds.length}</b><small>{t('profile.seen')}</small></button>
        <button class="stat" onClick={() => show('routes')}><b>{walks.value.length}</b><small>{t('profile.walked')}</small></button>
        <a class="stat" href={href('/saved')}><b>{nSaved}</b><small>{t('profile.savedN')}</small></a>
      </div>

      <h2 class="h2">{t('profile.tabSettings')}</h2>
      <p class="ink-2 small">{t('profile.settingsNote')}</p>
      {!sc ? <p class="muted">{t('common.loadingSettings')}</p> : sc.fields.filter((f) => !['language', 'timeBudgetMinutes', 'withChild'].includes(f.name)).map((f) => (
        <ProfileField key={f.name} f={f} value={profile.value[f.name]} onChange={(v) => saveProfile({ [f.name]: v } as Partial<P>)} />
      ))}

      <section class="profile-part" id="finds">
        <h2 class="h2">{t('profile.tabFinds')}</h2>
        {discoveries.value.length === 0
          ? <p class="ink-2 small">{t('profile.findsEmpty')}</p>
          : <ul class="lib-list">{discoveries.value.map((d) => <li key={d.place.id}><PlaceCard place={d.place} meta={fmtWhen(d.at)} onOpen={() => openPlace(d.place)} /></li>)}</ul>}
      </section>

      <section class="profile-part" id="routes">
        <h2 class="h2">{t('profile.tabRoutes')}</h2>
        {walks.value.length === 0
          ? <><p class="ink-2 small">{t('profile.walksEmpty')}</p><a class="btn ghost" href={href('/route')}><span>{t('profile.firstRoute')}</span></a></>
          : <ul class="lib-list">{walks.value.map((w) => (
              <li key={w.id}><RouteCard r={w} meta={t('profile.walkMeta', { when: fmtWhen(w.finishedAt), v: w.visited, n: routeSteps(w.route).length })} /></li>
            ))}</ul>}
        {savedRoutes.value.length > 0 && <a class="btn quiet sm" href={href('/saved', { tab: 'routes' })}>{t('profile.savedRoutes', { n: savedRoutes.value.length })}</a>}
      </section>

      <section class="card app-block">
      <h2 class="h2">{t('profile.app')}</h2>
      {sc?.fields.filter((f) => f.name === 'language').map((f) => (
        <ProfileField key={f.name} f={f} value={profile.value[f.name]} onChange={(v) => saveProfile({ [f.name]: v } as Partial<P>)} />
      ))}
      <fieldset class="field">
        <legend class="h3">{t('theme.title')}</legend>
        <div class="seg" role="radiogroup">
          {(['system', 'light', 'dark'] as const).map((c) => (
            <button key={c} type="button" role="radio" aria-checked={themeChoice.value === c} onClick={() => setTheme(c)}>{t(`theme.${c}`)}</button>
          ))}
        </div>
      </fieldset>
      {installed.value
        ? <p class="ink-2 small">{t('profile.installed')}</p>
        : installEvent.value
          ? <button class="btn" onClick={async () => { if (await install()) toast(t('profile.installDone')); }}><Icon name="download" /><span>{t('profile.install')}</span></button>
          : <p class="ink-2 small">{t('profile.installHint')}</p>}
      <ConfirmButton class="btn ghost danger" label={t('profile.reset')} ask={t('profile.resetAsk')}
        onConfirm={() => { resetLibrary(); resetProfile(); setTheme('system'); endWalk(); toast(t('profile.resetDone')); }} />
      </section>
      <NovgorodSketch class="corner-sketch" />
      {isMock() && <p class="muted small">{t('profile.mock')} <a href="?mock=0">?mock=0</a></p>}
    </main>
  );
}
