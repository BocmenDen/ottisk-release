import { useEffect, useId, useLayoutEffect, useRef, useState } from 'preact/hooks';
import type { PhotoMark } from '../api/types';
import { placeLabels, type Rect } from '../lib/markLayout';

function pictureBox(img: HTMLImageElement): Rect | null {
  const { naturalWidth: w, naturalHeight: h, clientWidth, clientHeight } = img;
  if (!w || !h || !clientWidth || !clientHeight) return null;
  const scale = Math.min(clientWidth / w, clientHeight / h);
  return {
    left: img.offsetLeft + (clientWidth - w * scale) / 2,
    top: img.offsetTop + (clientHeight - h * scale) / 2,
    width: w * scale,
    height: h * scale,
  };
}

const px = (r: Rect) => ({ left: `${r.left}px`, top: `${r.top}px`, width: `${r.width}px`, height: `${r.height}px` });

const nearest = (r: Rect, x: number, y: number) =>
  [Math.max(r.left, Math.min(x, r.left + r.width)), Math.max(r.top, Math.min(y, r.top + r.height))];

function Leader({ frame, label }: { frame: Rect; label: Rect }) {
  const [x1, y1] = nearest(frame, label.left + label.width / 2, label.top + label.height / 2);
  const [x2, y2] = nearest(label, x1, y1);
  return Math.hypot(x2 - x1, y2 - y1) > 8 ? <line class="mark-leader" x1={x1} y1={y1} x2={x2} y2={y2} /> : null;
}

export function PhotoMarks({ img, marks, active }: { img: HTMLImageElement; marks: PhotoMark[]; active?: string | null }) {
  const [box, setBox] = useState<Rect | null>(null);
  const [places, setPlaces] = useState<Rect[]>([]);
  const layer = useRef<HTMLSpanElement>(null);
  const mask = useId();

  useEffect(() => {
    const measure = () => setBox(pictureBox(img));
    const observer = new ResizeObserver(measure);
    observer.observe(img);
    img.addEventListener('load', measure);

    document.fonts.ready.then(measure);
    measure();
    return () => { observer.disconnect(); img.removeEventListener('load', measure); };
  }, [img]);

  const frames: Rect[] = box ? marks.map((m) => ({ left: m.x * box.width, top: m.y * box.height, width: m.w * box.width, height: m.h * box.height })) : [];

  useLayoutEffect(() => {
    if (!box || !layer.current) return;
    const sizes = Array.from(layer.current.querySelectorAll<HTMLElement>('.mark-label'), (el) => ({ width: el.offsetWidth, height: el.offsetHeight }));
    setPlaces(placeLabels(box, frames, sizes));
  }, [box, marks.map((m) => m.label).join('|')]);

  if (!box) return null;
  const lit = marks.map((m) => m.label === active);
  const focused = lit.some(Boolean);
  return (
    <span class={`marks${focused ? ' focused' : ''}`} ref={layer} style={px(box)}>
      <svg width={box.width} height={box.height} aria-hidden="true">
        <mask id={mask}>
          <rect width="100%" height="100%" fill="white" />
          {frames.map((f, i) => (!focused || lit[i]) && <rect key={i} x={f.left} y={f.top} width={f.width} height={f.height} rx="8" fill="black" />)}
        </mask>
        <rect class="mark-dim" width="100%" height="100%" mask={`url(#${mask})`} />
        {frames.map((f, i) => places[i] && <Leader key={`l${i}`} frame={f} label={places[i]} />)}
        {frames.map((f, i) => <rect key={i} class={`mark-frame${lit[i] ? ' lit' : ''}`} x={f.left} y={f.top} width={f.width} height={f.height} rx="8" />)}
      </svg>
      {marks.map((m, i) => (
        <span key={m.label} class={`mark-label${lit[i] ? ' lit' : ''}`}
          style={places[i] ? { left: `${places[i].left}px`, top: `${places[i].top}px` } : { left: '0', top: '0', visibility: 'hidden' }}>{m.label}</span>
      ))}
    </span>
  );
}
