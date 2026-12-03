import type { ComponentChildren } from 'preact';
import { Icon, type IconName } from './Icons';
import { kindIcon } from './kinds';

interface Props {
  lead: ComponentChildren;
  title: ComponentChildren;

  children?: ComponentChildren;
  onClick?: () => void;

  side?: ComponentChildren;

  end?: ComponentChildren;
  on?: boolean;
  class?: string;
  label?: string;
  pressed?: boolean;
  disabled?: boolean;
  popup?: boolean;
}

export function Row({ lead, title, children, onClick, side, end, on, class: cls = '', label, pressed, disabled, popup }: Props) {
  return (
    <div class={`row${on ? ' on' : ''} ${cls}`}>
      <button type="button" class="row-main" onClick={onClick} aria-label={label} aria-pressed={pressed} aria-haspopup={popup ? 'dialog' : undefined} disabled={disabled}>
        {lead}
        <span class="row-text"><b>{title}</b>{children}</span>
        {end ?? (side ? null : <Icon name="chev" class="row-chev" />)}
      </button>
      {side}
    </div>
  );
}

export function Thumb({ photo, kind = 'place', icon }: { photo?: string | null; kind?: string; icon?: IconName }) {
  return (
    <span class={`thumb${icon ? ' quiet' : ''}`}>
      {photo ? <img src={photo} alt="" loading="lazy" /> : <Icon name={icon ?? kindIcon(kind)} />}
    </span>
  );
}
