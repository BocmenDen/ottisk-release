import { useEffect, useState } from 'preact/hooks';
import type { Profile } from '../api/types';
import { loadSchema, profile, saveProfile, schema, withOverride } from '../state/profile';
import { ProfileField } from './ProfileField';
import { Icon } from './Icons';
import { Sheet } from './Sheet';
import { t } from '../i18n';

export function TuneSheet({ fields, title, action, onGo, onClose }: {
  fields: (keyof Profile)[];
  title: string;
  action: string;
  onGo: (p: Profile) => void;
  onClose?: () => void;
}) {
  useEffect(() => { if (!schema.value) loadSchema(); }, []);
  const [patch, setPatch] = useState<Partial<Profile>>({});
  const [remember, setRemember] = useState(false);
  const cur = { ...profile.value, ...patch };
  const list = (schema.value?.fields ?? []).filter((f) => fields.includes(f.name)).sort((a, b) => fields.indexOf(a.name) - fields.indexOf(b.name));
  const changed = Object.keys(patch).some((k) => JSON.stringify(patch[k as keyof Profile]) !== JSON.stringify(profile.value[k as keyof Profile]));

  const go = () => {
    if (remember && changed) saveProfile(patch);
    onGo(withOverride(patch));
  };

  return (
    <Sheet label={title} onClose={onClose}>
      <header class="tune-head">
        <h2 class="h2"><Icon name="sliders" /> {title}</h2>
        {onClose && <button class="ib" aria-label={t('common.close')} onClick={onClose}><Icon name="close" /></button>}
      </header>
      <div class="tune-body">
        {!schema.value ? <p class="muted">{t('common.loadingSettings')}</p> : list.map((f) => (
          <ProfileField key={f.name} f={f} value={cur[f.name]} onChange={(v) => setPatch((p) => ({ ...p, [f.name]: v }))} />
        ))}
      </div>
      <footer class="tune-foot">
        <label class={`tune-remember${changed ? '' : ' off'}`}>
          <input type="checkbox" checked={remember} disabled={!changed} onChange={(e) => setRemember(e.currentTarget.checked)} />
          {t('common.rememberAll')}
        </label>
        <button class="btn" onClick={go}><span>{action}</span><Icon name="arrow" /></button>
      </footer>
    </Sheet>
  );
}
