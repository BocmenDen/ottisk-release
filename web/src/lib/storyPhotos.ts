import type { Block, Extra, Photo } from '../api/types';

export function storyPhotos(cover: Photo | null, blocks: Block[], gallery: Photo[] = []): Photo[] {
  const all = [...gallery, ...(cover ? [cover] : []), ...blocks.flatMap(blockPhotos)];
  const seen = new Set<string>();
  return all.filter((photo) => !seen.has(photo.url) && !!seen.add(photo.url));
}

function blockPhotos(block: Block): Photo[] {
  const inItems = block.items.flatMap((item) => (item.photo ? [item.photo] : []));
  return [...inItems, ...block.extras.flatMap(extraPhotos), ...block.photos];
}

function extraPhotos(extra: Extra): Photo[] {
  switch (extra.type) {
    case 'gallery':
    case 'photo_timeline': return extra.items.map((item) => item.photo);
    default: return [];
  }
}
