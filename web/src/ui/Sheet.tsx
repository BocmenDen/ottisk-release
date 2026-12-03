import type { ComponentChildren } from 'preact';
import { useEffect, useRef } from 'preact/hooks';

const CLOSE_SHARE = 0.3;

const FLICK_SPEED = 0.5;
const FLICK_MIN = 24;

const OWN_GESTURE = '.ym-map, input[type="range"]';
const SLIDE_MS = 220;

export function Sheet({ label, onClose, children }: { label: string; onClose?: () => void; children: ComponentChildren }) {
  const panel = useRef<HTMLElement>(null);
  useSwipeDown(panel, onClose);
  return (
    <div class="tune-backdrop" onClick={(e) => { if (e.target === e.currentTarget) onClose?.(); }}>
      <section ref={panel} class="tune" role="dialog" aria-modal="true" aria-label={label}>
        <span class="tune-grip" aria-hidden="true" />
        {children}
      </section>
    </div>
  );
}

function atTop(from: Element, panel: Element): boolean {
  for (let node: Element | null = from; node; node = node === panel ? null : node.parentElement) {
    if (node.scrollTop > 0) return false;
  }
  return true;
}

function useSwipeDown(ref: { current: HTMLElement | null }, onClose?: () => void) {
  const close = useRef(onClose);
  close.current = onClose;
  useEffect(() => {
    const panel = ref.current!;
    let from: { x: number; y: number } | null = null;
    let dragging = false;
    let last = { y: 0, time: 0 };
    let speed = 0;
    let timer = 0;

    const place = (offset: number, animated: boolean) => {
      const still = matchMedia('(prefers-reduced-motion: reduce)').matches;
      panel.style.animation = 'none';
      panel.style.transition = animated && !still ? `transform ${SLIDE_MS}ms ease-out` : 'none';
      panel.style.transform = offset ? `translateY(${offset}px)` : '';
    };

    const start = (e: TouchEvent) => {
      const target = e.target as Element;
      dragging = false;
      from = close.current && e.touches.length === 1 && !target.closest(OWN_GESTURE) && atTop(target, panel)
        ? { x: e.touches[0].clientX, y: e.touches[0].clientY } : null;
      if (from) { last = { y: from.y, time: e.timeStamp }; speed = 0; }
    };
    const move = (e: TouchEvent) => {
      if (!from) return;
      const { clientX, clientY } = e.touches[0];
      const down = clientY - from.y, aside = Math.abs(clientX - from.x);
      if (!dragging) {

        if (e.touches.length > 1 || down <= 0 || aside > down) { from = null; return; }
        dragging = true;
      }
      e.preventDefault();
      if (e.timeStamp > last.time) speed = (clientY - last.y) / (e.timeStamp - last.time);
      last = { y: clientY, time: e.timeStamp };
      place(Math.max(0, down), false);
    };
    const end = (e: TouchEvent) => {
      if (!from || !dragging) { from = null; return; }
      const down = e.changedTouches[0].clientY - from.y;
      from = null;
      const flick = speed > FLICK_SPEED && down > FLICK_MIN && e.timeStamp - last.time < 100;
      if (e.type === 'touchend' && (down > panel.offsetHeight * CLOSE_SHARE || flick)) {
        place(panel.offsetHeight, true);
        const still = matchMedia('(prefers-reduced-motion: reduce)').matches;
        timer = window.setTimeout(() => close.current?.(), still ? 0 : SLIDE_MS);
      } else place(0, true);
    };

    panel.addEventListener('touchstart', start, { passive: true });
    panel.addEventListener('touchmove', move, { passive: false });
    panel.addEventListener('touchend', end);
    panel.addEventListener('touchcancel', end);
    return () => {
      clearTimeout(timer);
      panel.removeEventListener('touchstart', start);
      panel.removeEventListener('touchmove', move);
      panel.removeEventListener('touchend', end);
      panel.removeEventListener('touchcancel', end);
    };
  }, []);
}
