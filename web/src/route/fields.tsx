import { useState } from 'preact/hooks';
import type { SchemaField } from '../api/types';
import { fmtMin, t } from '../i18n';
import { Icon, type IconName } from '../ui/Icons';

export function TimeField({ f, value, onChange }: { f: SchemaField | undefined; value: number; onChange: (v: number) => void }) {
  const PRE = [{ v: 60, t: t('route.d1') }, { v: 120, t: t('route.d2') }, { v: 240, t: t('route.d3') }];
  const [exact, setExact] = useState(!PRE.some((x) => x.v === value));
  const min = f?.type === 'integer' ? f.min : 15, max = f?.type === 'integer' ? f.max : 600;
  return (
    <fieldset class="field">
      <legend class="h3">{t('route.duration')}</legend>
      <div class="seg" role="radiogroup">
        {PRE.map((x) => <button key={x.v} type="button" role="radio" aria-checked={!exact && value === x.v} onClick={() => { setExact(false); onChange(x.v); }}>{x.t}</button>)}
      </div>
      <p class="ink-2 small">{t('route.timeUsed', { t: fmtMin(value) })}</p>
      <button type="button" class="btn quiet sm" onClick={() => setExact(!exact)}>{exact ? t('route.exactV', { t: fmtMin(value) }) : t('route.exact')}</button>
      {exact && <input class="range" type="range" min={min} max={max} step={15} value={value} aria-label={f?.label ?? t('route.time')} onInput={(e) => onChange(Number(e.currentTarget.value))} />}
    </fieldset>
  );
}

export function Seg({ label, options, value, icon, onChange }: { label: string; options: { value: string; label: string }[]; value: string; icon: (v: string) => IconName; onChange: (v: string) => void }) {
  return (
    <div class="seg split" role="radiogroup" aria-label={label}>
      {options.map((o) => (
        <button key={o.value} type="button" role="radio" aria-checked={value === o.value} onClick={() => onChange(o.value)}><Icon name={icon(o.value)} />{o.label}</button>
      ))}
    </div>
  );
}
