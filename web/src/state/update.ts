import { effect, signal, untracked } from '@preact/signals';
import { registerSW } from 'virtual:pwa-register';
import { route } from '../lib/router';
import { t } from '../i18n';
import { toast } from '../ui/Toast';
import { scan } from './scan';

const CHECK_EVERY_MS = 30 * 60_000;

const newVersionReady = signal(false);

function canReload(): boolean {
  const screen = route.value.parts[0] ?? '';

  return screen === '' || (screen === 'scan' && ['opening', 'camera', 'start'].includes(scan.value.step));
}

export function startUpdates(): void {
  const activateNewVersion = registerSW({
    immediate: true,
    onNeedRefresh: () => { newVersionReady.value = true; },
    onRegisteredSW: (_url, registration) => {
      if (!registration) return;
      const check = () => { registration.update().catch(() => {   }); };
      setInterval(check, CHECK_EVERY_MS);
      document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') check(); });
    },
  });

  effect(() => {
    if (!newVersionReady.value) return;
    const now = canReload();
    const reload = () => { activateNewVersion(true); };
    untracked(() => {
      if (now) reload();
      else toast(t('update.ready'), { label: t('update.apply'), run: reload }, true);
    });
  });
}
