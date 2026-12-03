import type { ComponentChildren } from 'preact';
import { useEffect, useLayoutEffect, useRef, useState } from 'preact/hooks';
import { userIsAway } from '../state/idle';
import { bubbleDrawing, roughLine, type Tail } from '../lib/handDrawn';

export type Mood = 'idle' | 'busy' | 'confused' | 'route' | 'sleep' | 'search';

const ANIMATIONS: Record<Mood, string | null> = {
  idle: null,
  busy: null,
  confused: '/ottis/confused.webp',
  route: '/ottis/route.webp',
  sleep: '/ottis/sleep.webp',
  search: '/ottis/search.webp',
};

const RAYS = ([
  [[18, 30], [7, 18]], [[13, 50], [0, 46]], [[13, 68], [1, 73]],
  [[122, 30], [133, 18]], [[127, 50], [140, 46]], [[127, 68], [139, 73]],
] as const).map(([from, to], i) => roughLine([...from], [...to], 11 + i * 97, 1.3));

const SMALL = 48;

interface OttisProps {
  mood?: Mood;
  width?: number;

  stamp?: boolean;

  still?: boolean;
  class?: string;
}

export function Ottis({ mood = 'idle', width = 112, stamp = false, still = false, class: cls = '' }: OttisProps) {
  const shown = mood === 'idle' && userIsAway.value ? 'sleep' : mood;
  const animation = useAnimation(ANIMATIONS[shown]);
  const look = [`mood-${shown}`, stamp && 'stamp', still && 'still', animation && 'animated', cls].filter(Boolean).join(' ');
  return (
    <div class={`ottis ${look}`} style={{ width: `${width}px` }} aria-hidden="true">
      { }
      {width > SMALL && (
        <svg class="ottis-rays" viewBox="0 0 140 100" preserveAspectRatio="none" style={{ strokeWidth: `${Math.max(2.2, width * 0.036).toFixed(1)}px` }}>
          {RAYS.map((d, i) => <path key={i} d={d} class={`ray r${i % 3}`} />)}
        </svg>
      )}
      <span class="shadow" />
      <span class="ottis-tilt"><img src="/ottis.webp" alt="" width={240} height={171} /></span>
      {animation && <img class="ottis-animation" src={animation} alt="" />}
    </div>
  );
}

const loaded = new Map<string, Blob>();

async function loadAnimation(path: string): Promise<Blob> {
  const response = await fetch(path);
  if (!response.ok) throw new Error('no picture');
  const blob = await response.blob();
  loaded.set(path, blob);
  return blob;
}

export function preloadMood(mood: Mood): void {
  const path = ANIMATIONS[mood];
  if (path && !loaded.has(path)) loadAnimation(path).catch(() => {});
}

function useAnimation(path: string | null): string | null {
  const [url, setUrl] = useState<string | null>(null);

  useLayoutEffect(() => {
    if (!path || matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    let own: string | null = null;
    let wanted = true;
    const show = (blob: Blob) => { if (wanted) setUrl((own = URL.createObjectURL(blob))); };
    const ready = loaded.get(path);
    if (ready) show(ready);
    else loadAnimation(path).then(show).catch(() => {   });
    return () => { wanted = false; setUrl(null); if (own) URL.revokeObjectURL(own); };
  }, [path]);
  return url;
}

function Outline({ tail }: { tail: Tail }) {
  const svg = useRef<SVGSVGElement>(null);
  const [size, setSize] = useState<{ w: number; h: number } | null>(null);

  useLayoutEffect(() => {
    const bubble = svg.current!.parentElement!;

    const measure = () => setSize((old) => (old?.w === bubble.offsetWidth && old.h === bubble.offsetHeight ? old : { w: bubble.offsetWidth, h: bubble.offsetHeight }));
    const observer = new ResizeObserver(measure);
    observer.observe(bubble, { box: 'border-box' });
    measure();
    return () => observer.disconnect();
  }, []);
  return (
    <svg ref={svg} class="bubble-line" width={size?.w ?? 0} height={size?.h ?? 0} aria-hidden="true">
      {size && size.w > 0 && bubbleDrawing(size.w, size.h, tail).map((layer, i) => <path key={i} class={layer.kind} d={layer.d} />)}
    </svg>
  );
}

export function Bubble({ children, tail = 'bottom', class: cls = '', delay }: { children: ComponentChildren; tail?: Tail; class?: string; delay?: number }) {
  return (
    <div class={`bubble tail-${tail} ${cls}`} style={delay !== undefined ? { '--pop-delay': `${delay}s` } : undefined} role="status">
      <Outline tail={tail} />
      {children}
    </div>
  );
}

const wait = (ms: number) => new Promise((r) => setTimeout(r, ms));

export function Typewriter({ phrases, startDelay = 1100 }: { phrases: string[]; startDelay?: number }) {
  const [text, setText] = useState('');
  const first = useRef(true);
  useEffect(() => {
    let alive = true;

    const delay = first.current ? startDelay : 150;
    first.current = false;
    setText('');
    if (matchMedia('(prefers-reduced-motion: reduce)').matches) { setText(phrases[0]); return; }
    (async () => {
      await wait(delay);
      for (let i = 0; alive; i = (i + 1) % phrases.length) {
        const t = phrases[i];
        for (let k = 1; k <= t.length && alive; k++) { setText(t.slice(0, k)); await wait(32); }
        await wait(4200);
        for (let k = t.length; k >= 0 && alive; k -= 3) { setText(t.slice(0, k)); await wait(12); }
        await wait(250);
      }
    })();
    return () => { alive = false; };
  }, [phrases.join('|')]);

  return (
    <p class="typed">
      {phrases.map((phrase) => <span key={phrase} class="typed-room">{phrase}<i class="caret" /></span>)}
      <span><span>{text}</span><i class="caret" /></span>
    </p>
  );
}
