import { signal } from '@preact/signals';
import type { Block, Photo } from '../api/types';
import { findDetail } from '../lib/text';

const MAX_MARKS = 4;
const LIT_MS = 2200;

export const marksOf = (photo: Photo) => (photo.marks ?? []).slice(0, MAX_MARKS);

export const markFor = (block: Block, name: string) =>
  findDetail(block.photos.flatMap((photo) => marksOf(photo).map((mark) => ({ photo, mark }))), (found) => found.mark.label, name);

export const litDetail = signal<{ block: string; name: string } | null>(null);
let timer = 0;

export function showDetail(block: Block, name: string): void {
  const found = markFor(block, name);
  if (!found) return;
  document.getElementById(`block-${block.id}`)
    ?.querySelector(`.block-photos [data-photo="${CSS.escape(found.photo.url)}"]`)?.scrollIntoView({ behavior: 'smooth', block: 'center' });
  litDetail.value = { block: block.id, name: found.mark.label };
  clearTimeout(timer);
  timer = window.setTimeout(() => { litDetail.value = null; }, LIT_MS);
}
