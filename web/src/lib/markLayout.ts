export interface Rect { left: number; top: number; width: number; height: number }
export interface Size { width: number; height: number }

const GAP = 4;

const overlap = (a: Rect, b: Rect) =>
  a.left < b.left + b.width && b.left < a.left + a.width && a.top < b.top + b.height && b.top < a.top + a.height;

const clamp = (value: number, max: number) => Math.max(0, Math.min(value, max));

function candidates(frame: Rect, label: Size, picture: Size): Rect[] {
  const centre = frame.left + frame.width / 2 - label.width / 2;
  const middle = frame.top + frame.height / 2 - label.height / 2;
  const below = frame.top + frame.height + GAP;
  const above = frame.top - label.height - GAP;
  const spots: [number, number][] = [
    [centre, below], [centre, above],
    [frame.left + frame.width + GAP, middle], [frame.left - label.width - GAP, middle],
  ];
  for (let row = 0; row * (label.height + GAP) < picture.height; row++) {
    const step = row * (label.height + GAP);
    for (const top of [below + step, above - step]) {
      spots.push([centre, top], [centre - label.width * 0.75, top], [centre + label.width * 0.75, top]);
    }
  }
  return spots.map(([left, top]) => ({
    left: clamp(left, picture.width - label.width),
    top: clamp(top, picture.height - label.height),
    ...label,
  }));
}

export function placeLabels(picture: Size, frames: Rect[], labels: Size[]): Rect[] {
  const placed: Rect[] = [];
  frames.forEach((frame, i) => {
    const spots = candidates(frame, labels[i], picture);
    const free = (spot: Rect) => !placed.some((other) => overlap(spot, other));
    placed.push(
      spots.find((spot) => free(spot) && !frames.some((other) => overlap(spot, other)))
      ?? spots.find(free)
      ?? spots[0],
    );
  });
  return placed;
}
