const MAX_SIDE = 1280;
const QUALITY = 0.85;
const BLANK_DEVIATION = 9;
const BLANK_SHARE = 0.97;

export interface PreparedPhoto { jpeg: Blob; blank: boolean }

export async function preparePhoto(source: Blob | HTMLVideoElement, zoom = 1): Promise<PreparedPhoto> {
  const picture = source instanceof Blob ? await decode(source) : { image: source, width: source.videoWidth, height: source.videoHeight, free: () => {} };
  const width = picture.width / zoom, height = picture.height / zoom;
  const scale = Math.min(1, MAX_SIDE / Math.max(width, height));
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(width * scale);
  canvas.height = Math.round(height * scale);
  canvas.getContext('2d')!.drawImage(picture.image, (picture.width - width) / 2, (picture.height - height) / 2, width, height, 0, 0, canvas.width, canvas.height);
  picture.free();
  return { jpeg: await toJpeg(canvas), blank: looksBlank(canvas) };
}

async function decode(file: Blob): Promise<{ image: CanvasImageSource; width: number; height: number; free: () => void }> {
  try {
    const bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' });
    return { image: bitmap, width: bitmap.width, height: bitmap.height, free: () => bitmap.close() };
  } catch {

    const url = URL.createObjectURL(file);
    const image = new Image();
    await new Promise<void>((done, fail) => { image.onload = () => done(); image.onerror = () => fail(new Error('image')); image.src = url; });
    return { image, width: image.naturalWidth, height: image.naturalHeight, free: () => URL.revokeObjectURL(url) };
  }
}

const toJpeg = (canvas: HTMLCanvasElement) =>
  new Promise<Blob>((done, fail) => canvas.toBlob((blob) => (blob ? done(blob) : fail(new Error('encode'))), 'image/jpeg', QUALITY));

function looksBlank(source: HTMLCanvasElement): boolean {
  const side = 48;
  const small = document.createElement('canvas');
  small.width = side;
  small.height = side;
  const context = small.getContext('2d')!;
  context.drawImage(source, 0, 0, side, side);
  const pixels = context.getImageData(0, 0, side, side).data;

  const brightness: number[] = [];
  for (let i = 0; i < pixels.length; i += 4) brightness.push(0.299 * pixels[i] + 0.587 * pixels[i + 1] + 0.114 * pixels[i + 2]);
  const mean = brightness.reduce((sum, value) => sum + value, 0) / brightness.length;
  const deviation = Math.sqrt(brightness.reduce((sum, value) => sum + (value - mean) ** 2, 0) / brightness.length);
  const median = [...brightness].sort((a, b) => a - b)[brightness.length >> 1];
  const same = brightness.filter((value) => Math.abs(value - median) <= 6).length / brightness.length;
  return deviation < BLANK_DEVIATION || same >= BLANK_SHARE;
}
