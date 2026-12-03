import type { LatLon, Place, Profile, Route, RouteStop, SuggestPoint } from '../api/types';
import { distanceM } from './geo';

const SPEED = { walk: 80, car: 300 } as const;
const DETOUR = 1.25;

export const pointLocation = (point: SuggestPoint): LatLon | null =>
  point.place.lat != null && point.place.lon != null ? { lat: point.place.lat, lon: point.place.lon } : null;

export interface Estimate { order: SuggestPoint[]; minutes: number; meters: number }

export function estimateRoute(origin: LatLon, points: SuggestPoint[], profile: Profile): Estimate {
  let here = origin;
  let road = 0;
  const left = points.filter((point) => pointLocation(point));
  const order: SuggestPoint[] = [];
  while (left.length) {
    left.sort((a, b) => distanceM(here, pointLocation(a)!) - distanceM(here, pointLocation(b)!));
    const next = left.shift()!;
    road += distanceM(here, pointLocation(next)!) * DETOUR;
    here = pointLocation(next)!;
    order.push(next);
  }
  const visit = points.reduce((sum, point) => sum + point.visitMinutes, 0);
  return { order, minutes: Math.round(road / SPEED[profile.transport] + visit), meters: Math.round(road) };
}

export const stopPlaces = (stop: RouteStop) => stop.places ?? stop.points;

export interface RouteStep {

  order: number;
  place: Place;
  stop: RouteStop;

  minutes: number | null;
  meters: number | null;
  visitMinutes: number;
}

export function routeSteps(route: Route): RouteStep[] {
  return route.stops
    .flatMap((stop) => stopPlaces(stop).map((point, k) => ({
      place: point.place,
      stop,
      minutes: k === 0 ? stop.legMinutes : point.walkMinutes ?? null,
      meters: k === 0 ? stop.legMeters : point.walkMeters ?? null,
      visitMinutes: point.visitMinutes ?? Math.round(stop.visitMinutes / stopPlaces(stop).length),
    })))
    .map((step, index) => ({ ...step, order: index + 1 }));
}

export function routeTotals(route: Route): { places: number; road: number | null; visit: number; total: number | null } {
  const legsKnown = route.stops.every((stop) => stop.legMinutes != null);
  const road = route.walkMinutes ?? (legsKnown ? route.stops.reduce((sum, stop) => sum + (stop.legMinutes ?? 0), 0) : null);
  const visit = route.visitMinutes ?? route.stops.reduce((sum, stop) => sum + stop.visitMinutes, 0);
  const total = route.totalMinutes ?? (road != null ? road + visit : null);
  const places = route.stops.reduce((sum, stop) => sum + Math.max(1, stopPlaces(stop).length), 0);
  return { places, road, visit, total };
}
