export const dash = (d: string) => d.replace(/(\d)\s*[—–-]\s*(\d)/g, '$1–$2');

export const stripCites = (text: string) => text.replace(/\s*\[\d+(?:\s*[,;–-]\s*\d+)*\]/g, '');

export function chunk(p: string): string[] {
  if (p.length < 420) return [p];
  const sents = p.match(/[^.!?…]+[.!?…]+(\s|$)|[^.!?…]+$/g) ?? [p];
  const out: string[] = [];
  let cur = '';
  for (const s of sents) {
    if (cur && (cur + s).length > 380) { out.push(cur.trim()); cur = s; } else cur += s;
  }
  if (cur.trim()) out.push(cur.trim());
  return out;
}

const plain = (name: string) => name.trim().toLowerCase().replace(/ё/g, 'е');

export function findDetail<T>(list: T[], nameOf: (item: T) => string, wanted: string): T | undefined {
  const a = plain(wanted);
  if (!a) return undefined;
  return list.find((item) => plain(nameOf(item)) === a)
    ?? list.find((item) => { const b = plain(nameOf(item)); return !!b && (a.includes(b) || b.includes(a)); });
}
