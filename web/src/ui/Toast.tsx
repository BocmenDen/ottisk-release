import { signal } from '@preact/signals';

const msg = signal<{ text: string; n: number; action?: { label: string; run: () => void } } | null>(null);
let timer = 0;

export function toast(text: string, action?: { label: string; run: () => void }, sticky = false): void {
  clearTimeout(timer);
  msg.value = { text, n: (msg.value?.n ?? 0) + 1, action };
  if (!sticky) timer = window.setTimeout(() => { msg.value = null; }, action ? 6000 : 2200);
}

export function Toasts() {
  const m = msg.value;
  return m ? <div class="toast" key={m.n} role="status">{m.text}{m.action && <button type="button" class="btn quiet sm toast-act" onClick={() => { m.action!.run(); msg.value = null; }}>{m.action.label}</button>}</div> : null;
}
