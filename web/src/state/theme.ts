import { signal } from '@preact/signals';
import { store } from '../lib/storage';

export type ThemeChoice = 'system' | 'light' | 'dark';

const KEY = 'ottisk.theme';
const BAR_COLOR = { light: '#f4ebe0', dark: '#221b16' };
const systemDark = matchMedia('(prefers-color-scheme: dark)');

export const themeChoice = signal<ThemeChoice>(store.get<ThemeChoice>(KEY) ?? 'system');

export const darkTheme = signal(false);

function apply(): void {
  const choice = themeChoice.value;
  const name = choice === 'system' ? (systemDark.matches ? 'dark' : 'light') : choice;
  darkTheme.value = name === 'dark';
  document.documentElement.dataset.theme = name;
  document.querySelector('meta[name="theme-color"]')?.setAttribute('content', BAR_COLOR[name]);
}

export function setTheme(choice: ThemeChoice): void {
  themeChoice.value = choice;
  store.set(KEY, choice);
  apply();
}

systemDark.addEventListener('change', apply);
apply();
