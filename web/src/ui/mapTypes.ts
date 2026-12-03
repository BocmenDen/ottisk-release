import type { LatLon } from '../api/types';

export interface MapPlace { id: string; kind: string; lat: number; lon: number; name: string; badge?: string | null }
export interface MapView { s: number; w: number; n: number; e: number; lat: number; lon: number; zoom: number }

export interface MapProps {
  places: MapPlace[];
  me: LatLon | null;
  interactive?: boolean;
  big?: boolean;
  selectedId?: string | null;
  onSelect?: (id: string) => void;
  fitNearest?: number;
  fitPadding?: { tl: [number, number]; br: [number, number] };
  line?: [number, number][] | null;
  fitTo?: [number, number][] | null;
  class?: string;

  cluster?: boolean;

  autoFit?: boolean;

  initial?: { lat: number; lon: number; zoom: number };

  onMove?: (v: MapView) => void;

  flyTo?: { lat: number; lon: number; zoom?: number; n: number } | null;

  pin?: LatLon | null;
  onMapClick?: (at: LatLon) => void;
}
