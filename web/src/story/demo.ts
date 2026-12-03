import type { Block, BlockItem, Photo, StoryEvent, TimelinePhoto } from '../api/types';

const photo: Photo = {
  url: 'https://upload.wikimedia.org/wikipedia/commons/thumb/f/f3/%D0%92%D0%BD%D0%B5%D1%88%D0%BD%D0%B8%D0%B9_%D0%B2%D0%B8%D0%B4_%D0%93%D1%80%D0%B0%D0%BD%D0%BE%D0%B2%D0%B8%D1%82%D0%BE%D0%B9_%D0%BF%D0%B0%D0%BB%D0%B0%D1%82%D1%8B.jpg/640px-%D0%92%D0%BD%D0%B5%D1%88%D0%BD%D0%B8%D0%B9_%D0%B2%D0%B8%D0%B4_%D0%93%D1%80%D0%B0%D0%BD%D0%BE%D0%B2%D0%B8%D1%82%D0%BE%D0%B9_%D0%BF%D0%B0%D0%BB%D0%B0%D1%82%D1%8B.jpg',
  page: null, caption: 'Пример фото', author: 'Wikimedia Commons', license: 'Public domain', year: null, verified: true,
};
const svg = (w: number, h: number, a: string, b: string, label: string) =>
  'data:image/svg+xml;utf8,' + encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}"><defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="${a}"/><stop offset="1" stop-color="${b}"/></linearGradient></defs><rect width="100%" height="100%" fill="url(#g)"/><ellipse cx="${w / 2}" cy="${h * 0.38}" rx="${w * 0.17}" ry="${h * 0.15}" fill="#f1d9a8" opacity=".85"/><text x="50%" y="${h * 0.86}" font-family="serif" font-size="${w / 11}" fill="#f6efe0" text-anchor="middle">${label}</text></svg>`);
const pic = (n: number, w: number, h: number, a: string, b: string, caption: string): Photo => ({
  url: svg(w, h, a, b, caption), thumb: svg(w / 4, h / 4, a, b, caption), width: w, height: h,
  page: n % 2 ? 'https://commons.wikimedia.org/' : null, caption, author: 'Фото: Wikimedia Commons', license: 'CC BY-SA 4.0', year: null, verified: true,
});
const GAL: Photo[] = [
  pic(1, 800, 1000, '#7a3b24', '#d9a441', 'Спас Вседержитель'), pic(2, 900, 700, '#2f4a5a', '#8aa9b0', 'Фреска «Успение»'), pic(3, 700, 1000, '#5a2a3a', '#c98b6b', 'Богоматерь Знамение'),
  pic(4, 1000, 800, '#3a4a2a', '#b9b36a', 'Николай Чудотворец'), pic(5, 800, 1000, '#4a3560', '#b79ac4', 'Деисусный чин'), pic(6, 900, 900, '#6b2d2d', '#e0b080', 'Роспись свода'),
];
const item = (p: Partial<BlockItem>): BlockItem => ({ title: '', text: '', date: null, value: null, answer: null, mark: 'fact', photo: null, ...p });
const block = (id: string, form: Block['form'], items: BlockItem[], extra: Partial<Block> = {}): Block => ({
  id, title: `Форма «${form}»`, forYou: null, form, text: 'Пример формы: вступление блока со сноской [1].', look: [], items, extras: [], photos: [], ...extra,
});

const shot = (year: string, w: number, h: number, a: string, b: string, caption: string): TimelinePhoto => ({
  year, caption,
  photo: { url: svg(w, h, a, b, year), thumb: svg(w / 2, h / 2, a, b, year), width: w, height: h, page: 'https://commons.wikimedia.org/', caption: null, author: 'Архив (пример)', license: 'Public domain', year: null, verified: true },
});
export const DEMO_SHOTS: TimelinePhoto[] = [
  shot('1890-е', 800, 600, '#222222', '#999999', 'Вид с юга, пример подписи'),
  shot('1910-е', 600, 900, '#333333', '#bbbbbb', 'Вертикальный кадр'),
  shot('1944', 800, 600, '#111111', '#777777', 'После освобождения города'),
  shot('1950-е', 840, 600, '#2a2a2a', '#a5a5a5', 'Восстановление'),
  shot('1972', 800, 600, '#6a5a40', '#cbb98e', 'После реставрации'),
  shot('1995', 800, 600, '#3d5a6a', '#a9c3cc', 'Конец века'),
  shot('сейчас', 800, 600, '#2f6a45', '#b7d3a0', 'Так выглядит сегодня'),
];

export const DEMO_BLOCKS: Block[] = [
  block('photo_timeline', 'text', [], { title: 'Как менялся', text: '', extras: [{ type: 'photo_timeline', title: 'Как менялся', items: DEMO_SHOTS }] }),

  block('gallery', 'text', [], { title: 'Иконы и фрески', forYou: 'Иконы и фрески', text: '', extras: [{ type: 'gallery', title: 'Иконы и фрески', items: GAL.slice(0, 4).map((p, i) => ({ photo: i === 1 ? { ...p, thumb: undefined, width: undefined, height: undefined } : p })) }] }),
  block('d-gallery', 'text', [], { title: 'Иконы и фрески', forYou: 'Иконы и фрески', extras: [{ type: 'gallery', title: 'Иконы', items: GAL.map((photo) => ({ photo })) }], photos: [] }),
  block('d-text', 'text', [item({ title: 'Подзаголовок', text: 'Обычный абзац [2].' }), item({ text: 'Предание о постройке.', mark: 'tradition' })]),
  block('d-cards', 'cards', [item({ title: 'Карточка 1', text: 'С фото.', photo }), item({ title: 'Карточка 2', text: 'Версия.', mark: 'hypothesis', photo })]),
  block('d-timeline', 'timeline', [item({ date: '1433', text: 'Событие [1].' }), item({ date: 'XVII век', text: 'Ещё событие.', mark: 'hypothesis' })]),
  block('d-glossary', 'glossary', [item({ title: 'Нервюра', text: 'Ребро свода.' }), item({ title: 'Руст', text: 'Обработка камня.' })]),
  block('d-numbers', 'numbers', [item({ value: '1433', text: 'год закладки' }), item({ value: '3', text: 'этажа' })]),
  block('d-quote', 'quote', [item({ title: 'Летописец', text: 'Пример цитаты из источника.' })]),
  block('d-tasks', 'tasks', [item({ title: 'Найди на фасаде', text: 'Сколько стрельчатых окон?', answer: 'Пример ответа' })]),
  block('d-extras', 'text', [], {
    title: 'Вставки extras', forYou: 'Архитектура', look: ['фасад', 'своды'], photos: [photo],
    extras: [
      { type: 'quote', text: 'Пример цитаты-вставки.', who: 'Автор' },
      { type: 'number', value: '1433 год', caption: 'Пример числа' },
      { type: 'compare', leftTitle: 'Слева', left: 'Одна версия.', rightTitle: 'Справа', right: 'Другая версия.' },
      { type: 'riddle', text: 'Пример загадки?', answer: 'Отгадка' },
    ],
  }),
];

export function withDemoTimeline(e: StoryEvent): StoryEvent {
  if (e.type !== 'done') return e;
  const timeline = e.story.timeline.map((x, k) => (k < 2 ? { ...x, photo: DEMO_SHOTS[k].photo } : x));
  return { ...e, story: { ...e.story, timeline, blocks: [...e.story.blocks, DEMO_BLOCKS[0]] } };
}
