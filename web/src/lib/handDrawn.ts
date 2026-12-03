type Point = [number, number];

function noise(seed: number): () => number {
  let state = seed;
  return () => {
    state = (state * 48271) % 2147483647;
    return (state / 2147483647) * 2 - 1;
  };
}

const text = ([x, y]: Point) => `${x.toFixed(1)} ${y.toFixed(1)}`;

export type Tail = 'bottom' | 'top' | 'side';

export interface Layer { d: string; kind: 'paper' | 'ink' | 'faint' }

type Curve = [Point, Point, Point];

const add = ([x, y]: Point, [dx, dy]: Point, k = 1): Point => [x + dx * k, y + dy * k];
const unit = ([x1, y1]: Point, [x2, y2]: Point): Point => {
  const length = Math.hypot(x2 - x1, y2 - y1) || 1;
  return [(x2 - x1) / length, (y2 - y1) / length];
};

function trace(curves: Curve[]): Point[] {
  return curves.flatMap(([a, via, b], i) => Array.from({ length: i ? 16 : 17 }, (_, k): Point => {
    const t = (i ? k + 1 : k) / 16, u = 1 - t;
    return [u * u * a[0] + 2 * u * t * via[0] + t * t * b[0], u * u * a[1] + 2 * u * t * via[1] + t * t * b[1]];
  }));
}

const polygon = (points: Point[]) => `M${points.map(text).join('L')}Z`;

function ribbon(line: Point[], width: number, phase: number): string {
  const lengths = line.reduce<number[]>((all, p, i) => [...all, i ? all[i - 1] + Math.hypot(p[0] - line[i - 1][0], p[1] - line[i - 1][1]) : 0], []);
  const total = lengths[lengths.length - 1];
  const sides = line.map((p, i) => {
    const [dx, dy] = unit(line[Math.max(0, i - 1)], line[Math.min(line.length - 1, i + 1)]);
    const taper = Math.min(1, 0.25 + Math.min(lengths[i], total - lengths[i]) / 40);
    const half = (width / 2) * taper * (1 + 0.3 * Math.sin(lengths[i] / 37 + phase));
    return [add(p, [-dy, dx], half), add(p, [-dy, dx], -half)];
  });
  return polygon([...sides.map((s) => s[0]), ...sides.map((s) => s[1]).reverse()]);
}

function pass(w: number, h: number, seed: number, shake: number, first: number, crossed = true): Curve[] {
  const random = noise(seed);
  const most = Math.min(w, h) * 0.36;
  const [tl, tr, br, bl] = [24, 18, 28, 20].map((r) => Math.min(r, most));
  const shaken = (x: number, y: number): Point => [x + random() * shake, y + random() * shake];

  const sides = ([
    [[tl, 0], [w - tr, 0], [0, -5], [w, 0]],
    [[w, tr], [w, h - br], [3.5, 0], [w, h]],
    [[w - br, h], [bl, h], [0, 4.5], [0, h]],
    [[0, h - bl], [0, tl], [-3.5, 0], [0, 0]],
  ] as [Point, Point, Point, Point][]).map(([from, to, out, corner]) => {
    const a = shaken(...from), b = shaken(...to);

    const long = Math.min(1, Math.hypot(to[0] - from[0], to[1] - from[1]) / 60);
    return { a, b, via: add(shaken((a[0] + b[0]) / 2, (a[1] + b[1]) / 2), out, (1.4 + random() * 0.4) * long), corner: shaken(...corner) };
  });
  const order = [0, 1, 2, 3].map((i) => sides[(first + i) % 4]);
  const curves: Curve[] = order.flatMap((side, i): Curve[] => {
    const next = order[(i + 1) % 4];
    const body: Curve = [side.a, side.via, side.b];
    return i < 3 || !crossed ? [body, [side.b, side.corner, next.a]] : [body];
  });
  if (!crossed) return curves;
  const head = order[0], tail = order[3];

  const reach = [tl, tr, br, bl][first] + 4 + (random() + 1) * 2;
  const start = add(head.a, unit(head.via, head.a), reach);
  const end = add(tail.b, unit(tail.via, tail.b), reach);
  return [[start, add(head.a, [random(), random()], shake), head.a], ...curves, [tail.b, add(tail.b, [random(), random()], shake), end]];
}

function tailLayers(w: number, h: number, tail: Tail): Layer[] {

  const [base, out, along, lean]: [Point, Point, Point, number] = tail === 'side'
    ? [[-2, h / 2], [-1, 0], [0, 1], 0]
    : tail === 'top' ? [[w / 2, -2], [0, -1], [1, 0], 0] : [[w / 2, h + 2], [0, 1], [1, 0], 0];
  const at = (side: number, outward: number): Point => add(add(base, along, side), out, outward);
  const tip = at(lean, 15);
  const left: Curve = [at(-11, -6), at(-4 + lean / 2, 6), tip];
  const right: Curve = [at(10, -7), at(2 + lean / 2, 3), add(tip, out, 1.5)];
  const paper = polygon([...trace([left]), ...trace([right]).reverse()]);
  return [
    { d: paper, kind: 'paper' },
    { d: ribbon(trace([left]), 2.4, 1), kind: 'ink' },
    { d: ribbon(trace([right]), 2.1, 3), kind: 'ink' },
    { d: ribbon(trace([[at(-9, -3), at(-6 + lean / 2, 9), add(tip, along, 1.5)]]), 1, 5), kind: 'faint' },
  ];
}

export function bubbleDrawing(w: number, h: number, tail: Tail): Layer[] {
  const main = trace(pass(w, h, 7, 1.2, 0, false));
  return [
    { d: polygon(main), kind: 'paper' },
    { d: ribbon([...main, ...main.slice(1, 12)], 2.6, 0), kind: 'ink' },
    { d: ribbon(trace(pass(w, h, 1234, 2.6, 1)), 1.7, 2), kind: 'ink' },
    { d: ribbon(trace(pass(w, h, 5011, 3.2, 3)), 1.1, 4), kind: 'faint' },
    ...tailLayers(w, h, tail),
  ];
}

export function roughLine([x1, y1]: Point, [x2, y2]: Point, seed: number, shake: number): string {
  const random = noise(seed);
  const steps = 5;
  const length = Math.hypot(x2 - x1, y2 - y1) || 1;
  const points = Array.from({ length: steps + 1 }, (_, i): Point => {
    const t = i / steps;
    const aside = (i % 2 ? 1 : -1) * (0.4 + Math.abs(random()) * 0.6) * shake;
    return [x1 + (x2 - x1) * t - ((y2 - y1) / length) * aside, y1 + (y2 - y1) * t + ((x2 - x1) / length) * aside];
  });
  return `M${points.map(text).join('L')}`;
}
