import { signal } from '@preact/signals';

const DIGITAL_MAX = 4;

export const zoom = signal({ value: 1, max: DIGITAL_MAX, native: false });

type ZoomCapabilities = MediaTrackCapabilities & { zoom?: { min: number; max: number } };

let track: MediaStreamTrack | null = null;

let base = 1;
let applying = false;

export function attachZoom(stream: MediaStream): void {
  track = stream.getVideoTracks()[0] ?? null;
  const range = (track?.getCapabilities?.() as ZoomCapabilities | undefined)?.zoom;
  base = (track?.getSettings() as { zoom?: number } | undefined)?.zoom ?? range?.min ?? 1;
  const native = !!range && base > 0 && range.max > base;
  zoom.value = { value: 1, max: native ? range.max / base : DIGITAL_MAX, native };
}

export function setZoom(value: number): void {
  const next = Math.min(zoom.value.max, Math.max(1, value));
  if (next === zoom.value.value) return;
  zoom.value = { ...zoom.value, value: next };
  if (zoom.value.native) applyNative();
}

export const digitalZoom = () => (zoom.value.native ? 1 : zoom.value.value);

async function applyNative(): Promise<void> {
  if (applying) return;
  applying = true;
  let sent = 0;
  try {
    while (track && zoom.value.native && sent !== zoom.value.value) {
      sent = zoom.value.value;
      await track.applyConstraints({ advanced: [{ zoom: sent * base } as MediaTrackConstraintSet] });
    }
  } catch {

    zoom.value = { ...zoom.value, max: DIGITAL_MAX, native: false };
  }
  applying = false;
}
