import type { LatLon } from '../api/types';

const HEAD_BYTES = 256 * 1024;

const APP1 = 0xffe1;
const START_OF_SCAN = 0xffda;
const EXIF_MARK = 0x45786966;
const GPS_POINTER_TAG = 0x8825;
const TAG = { latRef: 1, lat: 2, lonRef: 3, lon: 4 };

export async function readPhotoLocation(file: Blob): Promise<LatLon | null> {
  try {
    return parseLocation(new DataView(await file.slice(0, HEAD_BYTES).arrayBuffer()));
  } catch {
    return null;
  }
}

function parseLocation(data: DataView): LatLon | null {
  const tiff = findTiff(data);
  if (tiff === null) return null;
  const little = data.getUint16(tiff) === 0x4949;
  const u16 = (at: number) => data.getUint16(at, little);
  const u32 = (at: number) => data.getUint32(at, little);

  const readDirectory = (at: number) => {
    const entries = new Map<number, number>();
    for (let i = 0; i < u16(at); i++) {
      const entry = at + 2 + i * 12;
      entries.set(u16(entry), entry + 8);
    }
    return entries;
  };

  const pointer = readDirectory(tiff + u32(tiff + 4)).get(GPS_POINTER_TAG);
  if (pointer === undefined) return null;
  const gps = readDirectory(tiff + u32(pointer));

  const letter = (tag: number) => {
    const at = gps.get(tag);
    return at === undefined ? '' : String.fromCharCode(data.getUint8(at));
  };

  const degrees = (tag: number) => {
    const at = gps.get(tag);
    if (at === undefined) return NaN;
    const start = tiff + u32(at);
    const part = (n: number) => u32(start + n * 8) / u32(start + n * 8 + 4);
    return part(0) + part(1) / 60 + part(2) / 3600;
  };

  const latRef = letter(TAG.latRef);
  const lonRef = letter(TAG.lonRef);
  if (!'NS'.includes(latRef) || !'EW'.includes(lonRef) || !latRef || !lonRef) return null;
  const lat = degrees(TAG.lat) * (latRef === 'S' ? -1 : 1);
  const lon = degrees(TAG.lon) * (lonRef === 'W' ? -1 : 1);
  const valid = Math.abs(lat) <= 90 && Math.abs(lon) <= 180 && !(lat === 0 && lon === 0);
  return valid ? { lat, lon } : null;
}

function findTiff(data: DataView): number | null {
  if (data.getUint16(0) !== 0xffd8) return null;
  let at = 2;
  while (at + 10 <= data.byteLength) {
    const marker = data.getUint16(at);
    if (marker === START_OF_SCAN || marker >> 8 !== 0xff) return null;
    if (marker === APP1 && data.getUint32(at + 4) === EXIF_MARK) return at + 10;
    at += 2 + data.getUint16(at + 2);
  }
  return null;
}
