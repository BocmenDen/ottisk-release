import type { PlaceKind } from '../api/types';
import type { IconName } from './Icons';
import { lang } from '../i18n';

export const KIND_ICON: Record<PlaceKind, IconName> = {
  temple: 'temple', monastery: 'monastery', fortress: 'fortress', museum: 'museum', monument: 'monument', building: 'building',
  archaeology: 'archaeology', viewpoint: 'viewpoint', tower: 'fortress', place: 'place',
};

export const KIND_LABEL: Record<PlaceKind, { ru: string; en: string }> = {
  temple: { ru: 'храм', en: 'church' },
  monastery: { ru: 'монастырь', en: 'monastery' },
  fortress: { ru: 'крепость', en: 'fortress' },
  museum: { ru: 'музей', en: 'museum' },
  monument: { ru: 'памятник', en: 'monument' },
  building: { ru: 'здание', en: 'building' },
  archaeology: { ru: 'раскоп', en: 'archaeology' },
  viewpoint: { ru: 'смотровая', en: 'viewpoint' },
  tower: { ru: 'башня', en: 'tower' },
  place: { ru: 'место', en: 'place' },
};

export const kindIcon = (k: string): IconName => KIND_ICON[k as PlaceKind] ?? 'place';

export const kindLabel = (k: string, l: 'ru' | 'en' = lang.value) => KIND_LABEL[k as PlaceKind]?.[l] ?? KIND_LABEL.place[l];
