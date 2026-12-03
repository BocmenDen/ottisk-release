import { useRef } from 'preact/hooks';
import { lang } from '../i18n';
import { setZoom, zoom } from '../state/zoom';

const PRESETS = [1, 2];

export function usePinchZoom() {
  const fingers = useRef(new Map<number, { x: number; y: number }>());
  const start = useRef({ distance: 0, zoom: 1 });
  const distance = () => {
    const [a, b] = [...fingers.current.values()];
    return Math.hypot(a.x - b.x, a.y - b.y);
  };
  const lift = (e: PointerEvent) => { fingers.current.delete(e.pointerId); };
  return {
    onPointerDown: (e: PointerEvent) => {
      fingers.current.set(e.pointerId, { x: e.clientX, y: e.clientY });
      if (fingers.current.size === 2) start.current = { distance: distance(), zoom: zoom.value.value };
    },
    onPointerMove: (e: PointerEvent) => {
      if (!fingers.current.has(e.pointerId)) return;
      fingers.current.set(e.pointerId, { x: e.clientX, y: e.clientY });
      if (fingers.current.size === 2 && start.current.distance > 0) setZoom(start.current.zoom * distance() / start.current.distance);
    },
    onPointerUp: lift,
    onPointerCancel: lift,
    onPointerLeave: lift,
  };
}

export function ZoomButtons() {
  const { value, max } = zoom.value;
  const presets = PRESETS.filter((preset) => preset <= max);
  if (presets.length < 2) return null;
  const current = [...presets].reverse().find((preset) => value >= preset - 0.05)!;
  return (
    <div class="scan-zoom">
      {presets.map((preset) => (
        <button key={preset} type="button" aria-pressed={preset === current} onClick={() => setZoom(preset)}>
          {(preset === current ? value : preset).toLocaleString(lang.value, { maximumFractionDigits: 1 })}×
        </button>
      ))}
    </div>
  );
}
