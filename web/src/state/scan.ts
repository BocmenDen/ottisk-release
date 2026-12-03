import { signal } from '@preact/signals';
import type { LatLon, Place, RecognizeCandidate, RecognizeResult } from '../api/types';
import { api, ApiError, errorText } from '../api/client';
import { locate, type Located } from '../lib/geo';
import { readPhotoLocation } from '../lib/exif';
import { preparePhoto, type PreparedPhoto } from '../lib/photo';
import { t } from '../i18n';
import { addPhotoVisit } from './library';
import { rememberPlaces } from './places';
import { attachZoom, digitalZoom } from './zoom';

export type ScanOutcome =
  | { kind: 'choose'; places: RecognizeCandidate[] }
  | { kind: 'notFound' }
  | { kind: 'blank' }
  | { kind: 'unavailable' }
  | { kind: 'error'; text: string };

export type ScanState =

  | { step: 'opening' }

  | { step: 'start' }
  | { step: 'camera'; stream: MediaStream }
  | { step: 'working'; preview: string | null }
  | { step: 'done'; outcome: ScanOutcome };

export const scan = signal<ScanState>({ step: 'opening' });
export const cameraDenied = signal(false);

export const deviceLocation = signal<Located | null>(null);

export const placeFromPhoto = signal(false);

export const debugPlace = signal<{ name: string; at: LatLon } | null>(null);

let request: AbortController | null = null;
let locating: Promise<Located> | null = null;

let active = false;

let cameraRequest = 0;

export function findDevice(): Promise<Located> {
  locating = locate().then((located) => (deviceLocation.value = located));
  return locating;
}

export function startScan(): void {
  stopScan();
  active = true;
  openCamera();
}

export function stopScan(): void {
  active = false;
  closeCamera();
  request?.abort();
  freePreview();
  placeFromPhoto.value = false;
  scan.value = { step: 'opening' };
}

export function choosePlace(place: Place): void {
  addPhotoVisit(place);
  rememberPlaces([place]);
}

async function openCamera(): Promise<void> {
  const mine = ++cameraRequest;
  let stream: MediaStream;
  try {
    if (!navigator.mediaDevices?.getUserMedia) throw new Error('no camera api');
    stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' } }, audio: false });
  } catch {
    if (mine !== cameraRequest || scan.value.step !== 'opening') return;
    cameraDenied.value = true;
    scan.value = { step: 'start' };
    return;
  }
  if (mine !== cameraRequest || scan.value.step !== 'opening' || document.hidden) {
    stream.getTracks().forEach((track) => track.stop());
    return;
  }
  cameraDenied.value = false;
  attachZoom(stream);
  scan.value = { step: 'camera', stream };
}

document.addEventListener('visibilitychange', () => {
  if (!active) return;
  if (document.hidden) {
    if (scan.value.step !== 'camera') return;
    closeCamera();
    scan.value = { step: 'opening' };
  } else if (scan.value.step === 'opening') openCamera();
});

export async function shoot(video: HTMLVideoElement): Promise<void> {
  if (video.videoWidth) await recognize(video);
}

export async function recognize(source: Blob | HTMLVideoElement): Promise<void> {
  request?.abort();
  const current = (request = new AbortController());
  placeFromPhoto.value = false;
  let photo: PreparedPhoto;
  let shotAt: LatLon | null;
  try {

    shotAt = source instanceof Blob ? await readPhotoLocation(source) : null;

    photo = await preparePhoto(source, source instanceof Blob ? 1 : digitalZoom());
  } catch {
    closeCamera();
    return finish({ kind: 'error', text: t('scan.badFile') });
  }
  if (current.signal.aborted) return;
  closeCamera();
  if (photo.blank) return finish({ kind: 'blank' });
  await send(photo.jpeg, shotAt, current.signal);
}

async function send(jpeg: Blob, shotAt: LatLon | null, signal: AbortSignal): Promise<void> {
  freePreview();
  placeFromPhoto.value = shotAt !== null && !debugPlace.value;
  scan.value = { step: 'working', preview: URL.createObjectURL(jpeg) };
  try {

    const at = debugPlace.value?.at ?? shotAt ?? (await devicePlace());
    const result = await api.recognize(jpeg, at, signal);
    if (!signal.aborted) finish(toOutcome(result));
  } catch (error) {
    if (!signal.aborted) finish(toFailure(error));
  }
}

async function devicePlace(): Promise<LatLon | null> {
  const located = await (locating ?? findDevice());
  return located.real ? located.at : null;
}

function finish(outcome: ScanOutcome): void {
  freePreview();
  scan.value = { step: 'done', outcome };
}

function toOutcome(result: RecognizeResult): ScanOutcome {

  const places = [...result.candidates].sort((a, b) => (b.confidence ?? 0) - (a.confidence ?? 0));
  rememberPlaces(places);
  const first = places[0];
  if (result.status === 'not_found' || !first) {
    addPhotoVisit(null);
    return { kind: 'notFound' };
  }

  return { kind: 'choose', places: places.slice(0, 3) };
}

function toFailure(error: unknown): ScanOutcome {
  const unavailable = error instanceof ApiError && (error.code === 'provider_not_configured' || error.code === 'provider_unavailable');
  if (unavailable) return { kind: 'unavailable' };
  return { kind: 'error', text: errorText(error) };
}

function closeCamera(): void {
  if (scan.value.step === 'camera') scan.value.stream.getTracks().forEach((track) => track.stop());
}

function freePreview(): void {
  if (scan.value.step === 'working' && scan.value.preview) URL.revokeObjectURL(scan.value.preview);
}
