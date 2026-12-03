import type { Block, ProgressStage, Story, StoryEvent, StoryMap, StoryObject } from './types';

export interface StoryDraft {
  object: StoryObject | null;
  blocks: Block[];
  map: StoryMap | null;

  story: Story | null;
  progress: { stage: ProgressStage; percent: number; text: string } | null;
  done: boolean;
}

export const emptyDraft = (): StoryDraft => ({ object: null, blocks: [], map: null, story: null, progress: null, done: false });

export function upsertBlock(blocks: Block[], b: Block): Block[] {
  const i = blocks.findIndex((x) => x.id === b.id);
  if (i < 0) return [...blocks, b];
  const next = blocks.slice();
  next[i] = b;
  return next;
}

export function applyStoryEvent(d: StoryDraft, e: StoryEvent): StoryDraft {
  switch (e.type) {
    case 'progress':

      return { ...d, progress: { stage: e.stage, text: e.text, percent: Math.max(e.percent, d.progress?.percent ?? 0) } };
    case 'object': return { ...d, object: e.object };
    case 'block': return { ...d, blocks: upsertBlock(d.blocks, e.block) };
    case 'map': return { ...d, map: e.map };
    case 'done': return { ...d, story: e.story, object: e.story.object, blocks: e.story.blocks, map: e.story.map, done: true, progress: d.progress && { ...d.progress, percent: 100 } };
    default: return d;
  }
}
