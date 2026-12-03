import type { Interest, Language, ProfileSchema, SchemaField } from '../api/types';

const LABELS: Record<Interest, Record<Language, string>> = {
  architecture: { ru: 'Архитектура', en: 'Architecture' },
  historyPeople: { ru: 'История и люди', en: 'History and people' },
  legends: { ru: 'Легенды', en: 'Legends' },
  art: { ru: 'Искусство', en: 'Art' },
  curiosities: { ru: 'Любопытные факты', en: 'Curious facts' },
  traditions: { ru: 'Культура и традиции', en: 'Culture and traditions' },
  museums: { ru: 'Музеи', en: 'Museums' },
};

const KEYS = Object.keys(LABELS) as Interest[];

export function upgradeInterests(saved: readonly string[], museums = false): Interest[] {
  const renamed = [...saved, ...(museums ? ['museums'] : [])].map((key) => (key === 'iconsFrescoes' ? 'art' : key));
  return [...new Set(renamed)].filter((key): key is Interest => KEYS.includes(key as Interest)).slice(0, 2);
}

export function upgradeSchema(schema: ProfileSchema, language: Language): ProfileSchema {
  const interests = schema.fields.find((field) => field.name === 'interests');
  const separate = (field: SchemaField) => (field.name as string) === 'museums';
  const complete = interests?.type !== 'multiSelect'
    || ['art', 'museums'].every((key) => interests.options.some((o) => o.value === key));
  if (complete && !schema.fields.some(separate)) return schema;
  const options = KEYS.map((value) => ({ value, label: LABELS[value][language] }));
  const fields = schema.fields
    .filter((field) => !separate(field))
    .map((field): SchemaField => (field.name === 'interests' && field.type === 'multiSelect' ? { ...field, options } : field));
  return { ...schema, fields };
}
