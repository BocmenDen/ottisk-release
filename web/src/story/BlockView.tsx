import type { ComponentChildren } from 'preact';
import { useState } from 'preact/hooks';
import type { Block, BlockItem, Extra } from '../api/types';
import { dash } from '../lib/text';
import { label, MarkTag, PhotoView, Rich } from './bits';
import { t } from '../i18n';
import { Icon } from '../ui/Icons';
import { litDetail, markFor, showDetail } from '../state/detail';
import { Gallery } from './Gallery';

function Reveal({ text, rich }: { text: string | null | undefined; rich?: boolean }) {
  const [open, setOpen] = useState(false);
  const body = text?.trim();
  if (!body) return null;
  return (
    <div class={`reveal${open ? ' open' : ''}`}>
      <button type="button" class="btn quiet sm reveal-btn" aria-expanded={open} onClick={() => setOpen(!open)}>
        <span>{t('story.answer')}</span><Icon name="chev" />
      </button>
      <div class="reveal-body" aria-hidden={!open}><div class="reveal-in">{rich ? <Rich text={body} /> : <p>{body}</p>}</div></div>
    </div>
  );
}

function Look({ block }: { block: Block }) {
  return (
    <div class="look">
      <b>{t('story.look')}</b>
      <div class="chips">
        {block.look.map((plate) => (markFor(block, plate)
          ? <button key={plate} type="button" class="chip" onClick={() => showDetail(block, plate)}>{plate}</button>
          : <span key={plate} class="look-tag">{plate}</span>))}
      </div>
    </div>
  );
}

function ItemBody({ block, item, class: cls, children }: { block: Block; item: BlockItem; class?: string; children: ComponentChildren }) {
  const name = item.title && markFor(block, item.title) ? item.title : null;
  return (
    <div class={`${cls ?? ''}${name ? ' to-photo' : ''}`} onClick={name ? () => showDetail(block, name) : undefined}>
      {item.title && (name

        ? <button type="button" class="to-photo-title h3">{item.title}<Icon name="chev" /></button>
        : <b class={cls ? 'h3' : undefined}>{item.title}</b>)}
      {children}
    </div>
  );
}

export function BlockView({ block }: { block: Block }) {
  const galleries = block.extras.filter((e) => e.type === 'gallery');

  const others = block.extras.filter((e) => e.type !== 'gallery' && e.type !== 'photo_timeline');
  const lit = litDetail.value?.block === block.id ? litDetail.value.name : null;
  const empty = !block.text && !block.items.length && !galleries.length && !others.length && !block.look.length && !block.photos.length;
  if (empty) return null;
  return (
    <article class="block" id={`block-${block.id}`}>
      <header class="block-head">
        <h2 class="h2">{label(block.title)}</h2>
        {block.forYou && <span class="foryou">{t('story.forYou', { x: block.forYou })}</span>}
      </header>
      <Rich text={block.text} />
      { }
      {galleries.map((e, i) => <ExtraView key={`g${i}`} e={e} heading={label(block.title)} />)}
      {block.items.length > 0 && <Items block={block} items={block.items.map((i) => ({ ...i, title: label(i.title) ?? '' }))} />}
      {others.map((e, i) => <ExtraView key={i} e={e} heading={label(block.title)} />)}
      { }
      {block.photos.length > 0 && (
        <div class={`block-photos n${Math.min(block.photos.length, 3)}`}>
          {block.photos.map((p) => <PhotoView key={p.url} photo={p} marked active={lit} />)}
        </div>
      )}
      {block.look.length > 0 && <Look block={block} />}
    </article>
  );
}

const longValue = (value: string | null | undefined) => ((value?.length ?? 0) > 10 ? ' long' : '');

function Items({ block, items }: { block: Block; items: BlockItem[] }) {
  switch (block.form) {
    case 'timeline':
      return (
        <ol class="f-timeline">
          {items.map((i, k) => (
            <li key={k}><time>{dash(i.date ?? i.title)}</time><div>{i.title && i.date && <b>{i.title}</b>}<Rich text={i.text} /><MarkTag mark={i.mark} /></div></li>
          ))}
        </ol>
      );
    case 'cards':
      return (
        <div class="f-cards">
          {items.map((i, k) => (
            <div key={k} class="f-card card">
              {i.photo && <PhotoView photo={i.photo} />}
              <ItemBody block={block} item={i} class="f-card-body"><Rich text={i.text} /><MarkTag mark={i.mark} /></ItemBody>
            </div>
          ))}
        </div>
      );
    case 'glossary':
      return (
        <dl class="f-glossary">
          {items.map((i, k) => <div key={k}><dt>{i.title}</dt><dd><Rich text={i.text} /><MarkTag mark={i.mark} /></dd></div>)}
        </dl>
      );
    case 'numbers':
      return (
        <div class="f-numbers">
          {items.map((i, k) => <div key={k} class={`f-number${longValue(i.value ?? i.title)}`}><b>{i.value ?? i.title}</b><Rich text={i.text} /><MarkTag mark={i.mark} /></div>)}
        </div>
      );
    case 'quote':
      return (
        <>{items.map((i, k) => <blockquote key={k} class="f-quote"><Rich text={i.text} />{i.title && <cite>— {i.title}</cite>}<MarkTag mark={i.mark} /></blockquote>)}</>
      );
    case 'tasks':
      return (
        <ol class="f-tasks">
          {items.map((i, k) => (
            <li key={k}>
              {i.title && <b>{i.title}</b>}<Rich text={i.text} />
              <Reveal text={i.answer} />
            </li>
          ))}
        </ol>
      );
    default:
      return <div class="f-text">{items.map((i, k) => <ItemBody key={k} block={block} item={i}><Rich text={i.text} /><MarkTag mark={i.mark} />{i.photo && <PhotoView photo={i.photo} />}</ItemBody>)}</div>;
  }
}

function ExtraView({ e, heading }: { e: Extra; heading: string | null }) {
  switch (e.type) {
    case 'quote':
      return <blockquote class="x-quote"><Rich text={e.text} />{label(e.who) && <cite>— {label(e.who)}</cite>}</blockquote>;
    case 'number':
      return <div class={`x-number${longValue(e.value)}`}><b>{e.value}</b>{label(e.caption) && <span>{label(e.caption)}</span>}</div>;
    case 'compare':
      return (
        <div class="x-compare">
          <div><b>{label(e.leftTitle) ?? t('story.one')}</b><Rich text={e.left} /></div>
          <div><b>{label(e.rightTitle) ?? t('story.other')}</b><Rich text={e.right} /></div>
        </div>
      );
    case 'riddle':
      return <div class="x-riddle"><b>{t('story.riddle')}</b><Rich text={e.text} /><Reveal text={e.answer} rich /></div>;
    case 'gallery':

      return <Gallery title={label(e.title) === heading ? null : label(e.title)} photos={e.items.map((i) => i.photo)} />;
    default:
      return null;
  }
}
