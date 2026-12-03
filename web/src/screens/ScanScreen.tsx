import { useEffect, useRef } from 'preact/hooks';
import type { Place, RecognizeCandidate } from '../api/types';
import { distanceM, fmtDist, walkMinutes } from '../lib/geo';
import { go } from '../lib/router';
import { t } from '../i18n';
import { DebugPlaceButton } from '../scan/DebugPlace';
import { usePinchZoom, ZoomButtons } from '../scan/Zoom';
import { digitalZoom } from '../state/zoom';
import { cameraDenied, choosePlace, debugPlace, deviceLocation, findDevice, placeFromPhoto, recognize, scan, shoot, startScan, stopScan, type ScanOutcome } from '../state/scan';
import { Icon } from '../ui/Icons';
import { Bubble, Ottis } from '../ui/Ottis';
import { PlaceCard } from '../ui/PlaceCard';
import { TopBar } from '../ui/TopBar';
import { toast } from '../ui/Toast';

const WALKABLE_M = 20_000;

function openPlace(place: Place): void {
  choosePlace(place);
  go(`/place/${encodeURIComponent(place.id)}`);
}

export function ScanScreen() {
  const state = scan.value;
  const cameraInput = useRef<HTMLInputElement>(null);
  const galleryInput = useRef<HTMLInputElement>(null);

  useEffect(() => { findDevice(); startScan(); return stopScan; }, []);

  const onFile = (input: HTMLInputElement) => {
    const file = input.files?.[0];
    input.value = '';
    if (file) recognize(file);
  };
  const openGallery = () => galleryInput.current?.click();

  const debug = import.meta.env.DEV || import.meta.env.VITE_DEBUG_PLACE === '1' ? <DebugPlaceButton /> : undefined;

  return (
    <>
      {state.step === 'opening' || state.step === 'camera'
        ? <LiveCamera stream={state.step === 'camera' ? state.stream : null} onGallery={openGallery} debug={debug} />
        : state.step === 'working' ? <Recognizing preview={state.preview} />
        : (
          <main class="screen scan">
            <TopBar title={t('stub.scanTitle')} flat right={debug} />
            <div class="scan-ottis">
              <Ottis mood={state.step === 'done' && state.outcome.kind !== 'choose' ? 'confused' : 'idle'} width={76} />
              <Bubble tail="side">{state.step === 'done' ? phrase(state.outcome) : t('scan.noCamera')}</Bubble>
            </div>
            {placeFromPhoto.value && <p class="muted small">{t('scan.placeFromPhoto')}</p>}
            {state.step === 'done'
              ? <Result outcome={state.outcome} />
              : <NoCamera onCamera={() => cameraInput.current?.click()} onGallery={openGallery} />}
          </main>
        )}
      <input ref={galleryInput} type="file" accept="image/*" hidden onChange={(e) => onFile(e.currentTarget)} />
      <input ref={cameraInput} type="file" accept="image/*" capture="environment" hidden onChange={(e) => onFile(e.currentTarget)} />
    </>
  );
}

function phrase(outcome: ScanOutcome): string {
  switch (outcome.kind) {
    case 'choose': return t(outcome.places.length === 1 ? 'scan.single' : 'scan.pick');
    case 'notFound': return t('scan.notFound');
    case 'blank': return t('scan.blank');
    case 'unavailable': return t('scan.unavailable');
    case 'error': return outcome.text;
  }
}

const enableLocation = async () => { if (!(await findDevice()).real) toast(t('scan.geoBlocked')); };
const locationOff = () => deviceLocation.value?.real === false && !debugPlace.value;

function LiveCamera({ stream, onGallery, debug }: { stream: MediaStream | null; onGallery: () => void; debug: preact.ComponentChildren }) {
  const video = useRef<HTMLVideoElement>(null);
  useEffect(() => {
    const element = video.current!;
    element.srcObject = stream;
    if (stream) element.play().catch(() => {});
  }, [stream]);
  const pinch = usePinchZoom();

  useEffect(() => {
    const stop = (e: Event) => e.preventDefault();
    document.addEventListener('gesturestart', stop);
    return () => document.removeEventListener('gesturestart', stop);
  }, []);
  return (
    <main class="screen fill scan-live" {...pinch}>
      <video ref={video} playsInline muted autoplay style={{ transform: `scale(${digitalZoom()})` }} />
      <TopBar title={t('stub.scanTitle')} right={debug} />
      <div class="scan-frame">
        <i /><i /><i /><i />
        {stream && <ZoomButtons />}
      </div>
      <div class="scan-bottom">
        <div class="scan-ottis">
          <Ottis width={96} />
          <Bubble tail="side">{t(locationOff() ? 'scan.noGeo' : 'scan.aim')}</Bubble>
        </div>
        {locationOff() && <button class="btn ghost sm" onClick={enableLocation}>{t('scan.geoOn')}</button>}
        <div class="scan-actions">
          <span class="ib" />
          <button class="shutter" aria-label={t('scan.shoot')} disabled={!stream} onClick={() => shoot(video.current!)}><i /></button>
          <button class="ib dark" aria-label={t('scan.gallery')} onClick={onGallery}><Icon name="gallery" /></button>
        </div>
      </div>
    </main>
  );
}

function Recognizing({ preview }: { preview: string | null }) {
  return (
    <main class="screen fill scan-work">
      {preview && <img class="scan-back" src={preview} alt="" />}
      <TopBar title={t('stub.scanTitle')} />
      <div class="scan-center">
        <div class="scan-ring">
          <svg viewBox="0 0 120 120" aria-hidden="true"><circle cx="60" cy="60" r="56" /><circle class="fill" cx="60" cy="60" r="56" pathLength={100} /></svg>
          <Ottis mood="search" width={112} />
        </div>
        { }
        <Bubble tail="top" delay={0}>{t('scan.working')}</Bubble>
        <h2 class="h2">{t('scan.title')}</h2>
        <p class="muted small scan-from">{placeFromPhoto.value ? t('scan.placeFromPhoto') : ''}</p>
      </div>
      <div class="pbar scan-progress"><i /></div>
    </main>
  );
}

function NoCamera({ onCamera, onGallery }: { onCamera: () => void; onGallery: () => void }) {
  return (
    <div class="scan-start">
      <button class="btn" onClick={onCamera}><Icon name="cam" /><span>{t(cameraDenied.value ? 'scan.phoneCamera' : 'scan.camera')}</span></button>
      <button class="btn ghost" onClick={onGallery}><span>{t('scan.gallery')}</span></button>
      {locationOff() && <button class="btn quiet" onClick={enableLocation}>{t('scan.geoOn')}</button>}
    </div>
  );
}

function Result({ outcome }: { outcome: ScanOutcome }) {
  if (outcome.kind === 'choose') {
    return (
      <section class="scan-found">
        <ul class="result-list">
          {outcome.places.map((place) => (
            <li key={place.id}><PlaceCard place={place} meta={distanceNote(place)} onOpen={() => openPlace(place)} /><Match place={place} /></li>
          ))}
        </ul>
        <button class="btn quiet" onClick={startScan}>{t('scan.again')}</button>
      </section>
    );
  }
  return (
    <section class="scan-found">
      <button class="btn" onClick={startScan}><span>{t(outcome.kind === 'blank' ? 'scan.retake' : 'scan.again')}</span></button>
      <button class="btn ghost" onClick={() => go('/search')}><Icon name="search" /><span>{t('scan.byName')}</span></button>
    </section>
  );
}

function distanceNote(place: Place): string | null {
  const here = debugPlace.value ? { at: debugPlace.value.at, real: true } : deviceLocation.value;
  if (!here?.real || place.lat == null || place.lon == null) return null;
  const meters = distanceM(here.at, { lat: place.lat, lon: place.lon });
  return meters > WALKABLE_M ? `≈ ${fmtDist(meters)}` : `≈ ${fmtDist(meters)} · ${walkMinutes(meters)} ${t('common.min')}`;
}

function Match({ place }: { place: RecognizeCandidate }) {
  if (place.confidence == null) return null;
  const percent = Math.round(place.confidence * 100);
  const label = t('scan.match', { p: percent });
  return <div class="match" aria-label={label}><i style={{ width: `${percent}%` }} /><span>{label}</span></div>;
}
