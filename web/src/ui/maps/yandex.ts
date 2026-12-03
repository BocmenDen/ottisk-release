import { lang } from '../../i18n';
import { LANG_EVENT } from '../../state/profile';

declare global {

  var ymaps3: any;
}

const YANDEX_KEY = (import.meta.env.VITE_YANDEX_MAPS_KEY as string | undefined)?.trim() ?? '';
const TIMEOUT_MS = 8000;

let job: Promise<boolean> | null = null;
let ready = false;
let loadedLang = '';

export const yandexReady = (): boolean => ready;

export function loadYandex(): Promise<boolean> {
  if (ready || !YANDEX_KEY) return Promise.resolve(ready);
  job ??= new Promise<boolean>((done) => {
    loadedLang = lang.value;
    const script = document.createElement('script');
    const finish = (ok: boolean) => {
      clearTimeout(timer);
      ready = ok;
      if (!ok) { script.remove(); job = null; }
      done(ok);
    };
    const timer = setTimeout(() => finish(false), TIMEOUT_MS);
    script.src = `https://api-maps.yandex.ru/v3/?apikey=${encodeURIComponent(YANDEX_KEY)}&lang=${lang.value === 'en' ? 'en_US' : 'ru_RU'}`;
    script.async = true;
    script.onload = () => { Promise.resolve(globalThis.ymaps3?.ready).then(() => finish(!!globalThis.ymaps3?.YMap), () => finish(false)); };
    script.onerror = () => finish(false);
    document.head.appendChild(script);
  });
  return job;
}

window.addEventListener(LANG_EVENT, () => { if (ready && loadedLang !== lang.value) location.reload(); });
