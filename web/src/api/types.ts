export type Interest = 'architecture' | 'historyPeople' | 'legends' | 'art' | 'curiosities' | 'traditions' | 'museums';
export type Style = 'basic' | 'guide' | 'kids' | 'art' | 'chronicle';
export type Depth = 'short' | 'medium' | 'detailed';
export type Transport = 'walk' | 'car';
export type Language = 'ru' | 'en';

export interface Profile {
  interests: Interest[];
  style: Style;
  depth: Depth;
  withChild: boolean;
  transport: Transport;
  timeBudgetMinutes: number;
  language: Language;
}

export interface Seen {
  objectIds: string[];
  factIds: string[];
}

export interface SchemaOption { value: string; label: string }
interface SchemaFieldBase { name: keyof Profile; label: string }
export type SchemaField =
  | (SchemaFieldBase & { type: 'multiSelect'; min: number; max: number; default: string[]; options: SchemaOption[] })
  | (SchemaFieldBase & { type: 'select'; default: string; options: SchemaOption[] })
  | (SchemaFieldBase & { type: 'boolean'; default: boolean })
  | (SchemaFieldBase & { type: 'integer'; min: number; max: number; default: number; presets?: number[] });
export interface ProfileSchema {
  fields: SchemaField[];
  seen?: Record<string, string>;
}

export interface LatLon { lat: number; lon: number }

export type PlaceKind = 'temple' | 'monastery' | 'fortress' | 'museum' | 'monument' | 'building' | 'archaeology' | 'viewpoint' | 'tower' | 'place';

export interface TimeRange { open: string; close: string }
export type Weekday = 'mon' | 'tue' | 'wed' | 'thu' | 'fri' | 'sat' | 'sun';
export interface Hours {

  week: Record<Weekday, TimeRange[] | null> | null;
  exceptions: string[];
  text: string;
  source: 'openstreetmap' | 'web';
  url: string | null;
  checkedAt: string | null;
}

export interface Place {
  id: string;
  name: string;

  hint?: string | null;

  about?: string | null;
  kind: PlaceKind;
  lat: number | null;
  lon: number | null;
  address: string | null;
  photo: string | null;
  website: string | null;
  hours: Hours | null;
}

export interface Photo {
  url: string;

  thumb?: string | null;
  width?: number | null;
  height?: number | null;
  page: string | null;
  caption: string | null;
  author: string | null;
  license: string | null;
  year: number | null;
  verified: boolean;

  marks?: PhotoMark[] | null;
}

export interface PhotoMark { x: number; y: number; w: number; h: number; label: string }

export interface ObjectsResult {
  objects: Place[];

  pending?: boolean;
}

export type RecognizeCandidate = Place & { confidence?: number };
export interface RecognizeResult {
  status: 'recognized' | 'ambiguous' | 'not_found';
  candidates: RecognizeCandidate[];
}

export type Mark = 'fact' | 'tradition' | 'hypothesis';
export type BlockForm = 'text' | 'cards' | 'timeline' | 'glossary' | 'numbers' | 'quote' | 'tasks';

export interface StoryObject {
  id: string;
  name: string;
  type: string | null;
  built: string | null;
  status: string | null;
  address: string | null;
  website: string | null;
  lat: number | null;
  lon: number | null;
}

export interface BlockItem {
  title: string;
  text: string;
  date: string | null;
  value: string | null;
  answer: string | null;
  mark: Mark;
  photo: Photo | null;
}

export type Extra =
  | { type: 'quote'; text: string; who?: string | null }
  | { type: 'number'; value: string; caption?: string | null }
  | { type: 'compare'; leftTitle?: string | null; left: string; rightTitle?: string | null; right: string }
  | { type: 'riddle'; text: string; answer: string }
  | { type: 'gallery'; title?: string | null; items: { photo: Photo }[] }
  | { type: 'photo_timeline'; title?: string | null; items: TimelinePhoto[] };

export interface Block {
  id: string;
  title: string;

  forYou: string | null;
  form: BlockForm;
  text: string;
  look: string[];
  items: BlockItem[];
  extras: Extra[];
  photos: Photo[];
}

export interface TimelineItem { date: string; text: string; mark: Mark; sources: number[]; photo?: Photo | null }

export interface TimelinePhoto { year: string; photo: Photo; caption?: string | null }
export interface Fact { id: string; text: string; mark: Mark; sources: number[] }
export interface Source { n: number; title: string; url: string }

export type Level = 1 | 2 | 3;
export interface MapPoint {
  place: Place;
  level: Level;
  reason: string;
  see: string;
  onRoute: boolean;
  order: number | null;
  source: string | null;
}
export interface StoryMap { title: string; points: MapPoint[] }

export interface Story {

  sparse?: boolean;
  object: StoryObject;
  essence: string | null;
  cover: Photo | null;
  blocks: Block[];
  timeline: TimelineItem[];
  facts: Fact[];
  gallery: Photo[];
  map: StoryMap | null;
  sources: Source[];
  warnings: string[];
}

export interface StoryRequest { objectId: string; profile: Profile; seen: Seen }

export type ProgressStage = 'search' | 'read' | 'write' | 'check' | 'photos' | 'map';
export type StoryEvent =
  | { type: 'progress'; stage: ProgressStage; percent: number; text: string }

  | { type: 'object'; object: StoryObject & { essence?: string | null; cover?: Photo | null }; essence?: string | null; cover?: Photo | null }
  | { type: 'block'; block: Block }
  | { type: 'map'; map: StoryMap }
  | { type: 'done'; story: Story }
  | { type: 'error'; code: ErrorCode; message: string; traceId: string };

export interface RoutePoint { place: Place; level: Level; reason: string;   walkMinutes?: number | null; walkMeters?: number | null; visitMinutes?: number }
export interface RouteStop {
  order: number;
  name: string;
  visitMinutes: number;

  legMinutes: number | null;
  legMeters: number | null;
  points: RoutePoint[];

  places?: RoutePoint[];
  walkMinutes?: number | null; walkMeters?: number | null; totalMinutes?: number | null;
}
export interface Route {
  stops: RouteStop[];

  totalMinutes: number | null;

  totalMeters: number | null;

  walkMinutes?: number | null; visitMinutes?: number | null; returnMinutes?: number | null; returnMeters?: number | null;

  geometry: [number, number][] | null;
  message: string | null;
  warnings: string[];
}

export interface SuggestPoint {
  place: Place;
  level: Level;
  reason: string;
  see: string;
  visitMinutes: number;
  preselected: boolean;

  required?: boolean;
}

export interface SuggestEstimate { stops: number; places: number; walkMinutes: number; visitMinutes: number; totalMinutes: number; totalMeters: number }
export interface SuggestResult { points: SuggestPoint[]; message: string | null; warnings: string[];   estimate?: SuggestEstimate | null;   starts?: StartArea[] }

export interface StartArea { title: string; center: LatLon; count: number; examples: { id: string; name: string; kind: string }[]; walkMinutes: number | null; carMinutes: number | null }
export interface StartsRequest { origin: LatLon; profile: Profile; seen: Seen }

export interface SuggestRequest { origin: LatLon; profile: Profile; seen: Seen; mustInclude?: string[] }

export interface RouteRequest { origin: LatLon; profile: Profile; seen: Seen; include?: string[] }
export const MAX_INCLUDE = 40;

export type ErrorCode =
  | 'bad_request' | 'object_not_found' | 'rate_limited' | 'provider_not_configured' | 'provider_unavailable' | 'timeout'
  | 'photo_too_large' | 'payload_too_large' | 'internal_error'
  | 'network' | 'aborted' | 'unknown';
export interface ApiErrorBody { code: ErrorCode; message: string; traceId: string }

export interface Health {
  status: 'ok' | 'degraded';
  checks: { name: string; status: 'ok' | 'unavailable'; detail: string }[];
}
