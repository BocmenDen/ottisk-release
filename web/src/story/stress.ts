import type { Block, BlockItem } from '../api/types';

const LONG_WORD = 'Достопримечательностепримечательность';
const RU = 'Белокаменная стена из десяти тысяч кубометров камня и кирпича, перестроенная в конце пятнадцатого века';
const EN = 'of stone and brick used for construction of the fortress walls and towers in the late fifteenth century';

const item = (p: Partial<BlockItem>): BlockItem => ({ title: '', text: '', date: null, value: null, answer: null, mark: 'fact', photo: null, ...p });
const block = (id: string, form: Block['form'], items: BlockItem[], extra: Partial<Block> = {}): Block => ({
  id, title: `${LONG_WORD} — a very long heading about the restoration of the cathedral`, forYou: null, form, text: '', look: [], items, extras: [], photos: [], ...extra,
});

export const STRESS_BLOCKS: Block[] = [
  block('s-extras', 'text', [], {
    forYou: 'Культура и традиции средневекового Великого Новгорода',
    look: ['фасад', 'белокаменные закомары с остатками древних фресок над западным порталом', LONG_WORD, 'the twelfth-century bronze doors with relief scenes'],
    extras: [
      { type: 'number', value: '10 thousand cubic meters', caption: EN },
      { type: 'number', value: '1 000 000 000 рублей серебром', caption: RU },
      { type: 'number', value: LONG_WORD, caption: 'подпись' },
      { type: 'number', value: '1433', caption: EN },
      { type: 'number', value: '12 м', caption: null },
      { type: 'quote', text: `${RU}. ${LONG_WORD}.`, who: `${LONG_WORD}, летописец при дворе архиепископа Евфимия Второго` },
      { type: 'compare', leftTitle: LONG_WORD, left: RU, rightTitle: 'According to the later chronicle tradition', right: EN },
      { type: 'riddle', text: `${RU}? ${LONG_WORD}?`, answer: `${LONG_WORD}. ${EN}` },
    ],
  }),
  block('s-numbers', 'numbers', [
    item({ value: '10 thousand cubic meters', text: EN }),
    item({ value: '1433', text: 'год закладки' }),
    item({ value: LONG_WORD, text: RU }),
    item({ value: '3', text: 'этажа' }),
    item({ value: '≈ 1 500 000', text: 'кирпичей' }),
  ]),
  block('s-cards', 'cards', [item({ title: LONG_WORD, text: RU, mark: 'hypothesis' }), item({ title: 'A very long card title about the golden dome and its restoration history', text: EN, mark: 'tradition' })]),
  block('s-timeline', 'timeline', [item({ date: 'вторая половина XVII — начало XVIII века', text: RU }), item({ date: LONG_WORD, title: LONG_WORD, text: EN })]),
  block('s-glossary', 'glossary', [item({ title: LONG_WORD, text: RU }), item({ title: 'Squinch (a corner arch supporting an octagonal drum)', text: EN })]),
  block('s-quote', 'quote', [item({ title: LONG_WORD, text: EN })]),
  block('s-tasks', 'tasks', [item({ title: LONG_WORD, text: RU, answer: LONG_WORD })]),
  block('s-text', 'text', [item({ title: LONG_WORD, text: `${RU}. https://example.org/${'a'.repeat(60)}`, mark: 'tradition' })]),
];
