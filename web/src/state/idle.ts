import { signal } from '@preact/signals';

const SLEEP_AFTER_MS = 60_000;
const ACTIONS = ['pointerdown', 'touchstart', 'keydown', 'wheel', 'scroll'];

export const userIsAway = signal(false);
let timer = 0;

function wakeUp(): void {
  userIsAway.value = false;
  clearTimeout(timer);
  timer = window.setTimeout(() => { userIsAway.value = true; }, SLEEP_AFTER_MS);
}

for (const name of ACTIONS) window.addEventListener(name, wakeUp, { capture: true, passive: true });
wakeUp();
