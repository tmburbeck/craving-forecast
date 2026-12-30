import type { PlantKind, SalusLook, StoryPaint, StorySlide } from '../types';
import { drawPlant, type Plant } from './garden';
import { Shore } from './looks';

function fmt2(n: number): string {
  return Number(n.toFixed(2)).toString();
}

export interface StoryShape {
  paint: StoryPaint;
  path: string;
  opacity: number;
  line: number;
}

export interface StoryPlantPlacement {
  x: number;
  y: number;
  size: number;
  plant: Plant;
}

export interface StoryLabel {
  x: number;
  text: string;
}

export interface StoryArt {
  hour: number;
  shapes: StoryShape[];
  plants: StoryPlantPlacement[];
  labels: StoryLabel[];
  ridge: number[];
  light: { x: number; y: number } | null;
  farTop: number;
  way: string | null;
}

export const STORY_WIDTH = 400;
export const STORY_HEIGHT = 460;
export const STORY_GROUND = 340;
export const STORY_LABEL_TOP = 354;
export const STORY_HILL_TOP = 130;

const HOURS = [8, 13, 18, 22] as const;
const PLACES = [56, 152, 248, 344] as const;
const NAMES = ['Morning', 'Afternoon', 'Evening', 'Late'] as const;
const REST = 316;

const PATH_UP =
  'M128 342C150 300 300 306 282 268C268 240 236 238 262 206C270 194 276 182 276 164C281 184 280 196 272 210C254 238 290 240 304 268C322 312 204 306 190 342Z';

function shape(paint: StoryPaint, path: string, opacity = 1, line = 0): StoryShape {
  return { paint, path, opacity, line };
}

function line(yFn: (x: number) => number): string {
  const pts: string[] = [];
  for (let i = 0; i <= 160; i++) {
    const x = i * 2.5;
    pts.push(`${fmt2(x)} ${fmt2(yFn(x))}`);
  }
  return 'M' + pts.join('L');
}

function closed(l: string): string {
  return l + 'V460H0Z';
}

function bump(x: number, at: number, wide: number): number {
  return Math.exp(-((x - at) * (x - at)) / (2 * wide * wide));
}

function low(look: SalusLook, y: number): number {
  return look === 'Ocean' ? REST - (REST - y) * 0.6 : y;
}

function far(y: number, look: SalusLook): StoryShape {
  return shape(
    'FarHill',
    closed(line((x) => (look === 'Ocean' ? y : y + 14 * Math.sin(x / 52 + 1.2))))
  );
}

function hill(look: SalusLook, yFn: (x: number) => number): StoryShape[] {
  if (look !== 'Ocean') {
    const out: StoryShape[] = [shape('Hill', closed(line(yFn)))];
    for (let i = 0; i < 6; i++) {
      out.push(shape('Contour', line((x) => yFn(x) + 10 + i * 15), 0.5 - i * 0.07, 1));
    }
    return out;
  }

  const peak = 25;
  const row = (r: number) =>
    line(
      (x) =>
        REST +
        r * 8 -
        (REST - low(look, yFn(x))) * (1 - r / 8) -
        Shore.ripple(x + (r % 2) * (peak / 2), peak)
    );
  const out: StoryShape[] = [shape('Hill', closed(row(0)))];
  for (let i = 1; i <= 6; i++) {
    out.push(shape('Contour', row(i), 0.6 - i * 0.06, 1));
  }
  out.push(shape('Contour', row(0), 1, 2));
  return out;
}

const EARTH: StoryShape[] = [
  shape('Soil', closed(line((x) => STORY_GROUND + 4 * Math.sin(x / 46)))),
  shape('Meadow', line((x) => STORY_GROUND + 4 * Math.sin(x / 46)), 1, 7),
];

const GLINT: StoryShape = shape(
  'Sun',
  Array.from(
    { length: 8 },
    (_, i) => `M${fmt2(276 - 9 - i * 5 + (i % 3) * 6)} ${fmt2(236 + i * 11)}h${fmt2(16 + i * 7)}`
  ).join(''),
  0.75,
  3
);

function wayUpShapes(look: SalusLook): StoryShape[] {
  return [look === 'Ocean' ? GLINT : shape('Contour', PATH_UP, 0.8)];
}

function disc(x: number, y: number, r: number): StoryShape[] {
  const circle = (size: number) =>
    `M${fmt2(x - size)} ${fmt2(y)}A${fmt2(size)} ${fmt2(size)} 0 1 1 ${fmt2(x + size)} ${fmt2(y)}A${fmt2(size)} ${fmt2(size)} 0 1 1 ${fmt2(x - size)} ${fmt2(y)}Z`;
  return [
    shape('Sun', circle(r * 2.3), 0.14),
    shape('Sun', circle(r * 1.5), 0.24),
    shape('Sun', circle(r)),
  ];
}

function rays(x: number, y: number): StoryShape[] {
  const out: StoryShape[] = [];
  for (let i = 0; i < 13; i++) {
    const angle = Math.PI * (1 + i / 12);
    const sin = Math.sin(angle);
    const cos = Math.cos(angle);
    const from = 82;
    const to = i % 2 === 0 ? 122 : 104;
    out.push(
      shape(
        'Sun',
        `M${fmt2(x + from * cos)} ${fmt2(y + from * sin)}L${fmt2(x + to * cos)} ${fmt2(y + to * sin)}`,
        0.75,
        4
      )
    );
  }
  return out;
}

const MEADOW_SPECS: readonly [number, PlantKind, number][] = [
  [26, 'Leafy', 70],
  [66, 'Flower', 104],
  [112, 'Grass', 54],
  [290, 'Grass', 58],
  [330, 'Flower', 118],
  [374, 'Leafy', 84],
];

function meadow(look: SalusLook, size: number, upTo = 1): StoryPlantPlacement[] {
  return MEADOW_SPECS.filter(([x]) => x <= STORY_WIDTH * upTo).map(([x, kind, tall], i) => ({
    x,
    y: STORY_GROUND + 6,
    size,
    plant: drawPlant(x / STORY_WIDTH, kind, tall, (i % 2) + 1, false, look),
  }));
}

interface PictureOpts {
  plants?: StoryPlantPlacement[];
  labels?: StoryLabel[];
  rays?: StoryShape[];
  wayUp?: boolean;
}

function picture(
  look: SalusLook,
  hour: number,
  sun: { x: number; y: number; size: number } | null,
  farTop: number,
  ridgeFn: (x: number) => number,
  opts: PictureOpts = {}
): StoryArt {
  const shapes: StoryShape[] = [
    ...(opts.rays ?? []),
    ...(sun ? disc(sun.x, sun.y, sun.size) : []),
    far(farTop, look),
    ...hill(look, ridgeFn),
    ...(opts.wayUp ? wayUpShapes(look) : []),
    ...EARTH,
  ];
  const ridge: number[] = [];
  for (let i = 0; i <= 40; i++) {
    ridge.push(ridgeFn((i * STORY_WIDTH) / 40));
  }
  return {
    hour,
    shapes,
    plants: opts.plants ?? [],
    labels: opts.labels ?? [],
    ridge,
    light: sun ? { x: sun.x, y: sun.y } : null,
    farTop,
    way: opts.wayUp ? PATH_UP : null,
  };
}

function whenArt(hills: readonly number[], look: SalusLook): StoryArt {
  const maxVal = Math.max(...hills);
  const top = maxVal > 0 ? hills.indexOf(maxVal) : 1;
  const yFn = (x: number) => {
    let sum = 0;
    for (let i = 0; i < 4; i++) {
      sum += Math.pow((hills[i] ?? 0) * bump(x, PLACES[i], 40), 3);
    }
    return 316 - 150 * Math.cbrt(sum) + 4 * Math.sin(x / 30);
  };
  return picture(
    look,
    HOURS[top],
    { x: PLACES[top], y: low(look, yFn(PLACES[top])) - 38, size: 17 },
    262,
    yFn,
    { labels: PLACES.map((x, i) => ({ x, text: NAMES[i] })) }
  );
}

function triedArt(weeks: readonly number[], look: SalusLook): StoryArt {
  const w0 = weeks[0] ?? 0;
  const w1 = weeks[1] ?? 0;
  return picture(
    look,
    9,
    { x: 200, y: low(look, 124), size: 22 },
    262,
    (x) => 316 - 150 * (w0 * bump(x, 110, 50) + w1 * bump(x, 290, 50)) + 3 * Math.sin(x / 30),
    {
      labels: [
        { x: 110, text: 'The week before' },
        { x: 290, text: 'Last week' },
      ],
    }
  );
}

export function storyArtFor(slide: StorySlide, look: SalusLook = 'Garden'): StoryArt {
  switch (slide.scene) {
    case 'When':
      return whenArt(slide.hills ?? [0, 0, 0, 0], look);
    case 'Around':
      return picture(look, 12, null, 250, (x) => 300 + 16 * Math.sin(x / 62), {
        plants: meadow(look, 0.62),
      });
    case 'Sleep':
      return picture(
        look,
        23,
        { x: 110, y: low(look, 96), size: 24 },
        262,
        (x) => 312 - 160 * bump(x, 110, 52) - 62 * bump(x, 290, 52),
        {
          labels: [
            { x: 110, text: 'After a short night' },
            { x: 290, text: 'Other days' },
          ],
        }
      );
    case 'Tried':
      return triedArt(slide.hills ?? [0, 0], look);
    case 'Rhythm':
      return picture(
        look,
        18,
        { x: 330, y: low(look, 118), size: 24 },
        262,
        (x) =>
          306 - 36 * bump(x, 60, 34) - 78 * bump(x, 180, 40) - 138 * bump(x, 330, 56),
        { plants: meadow(look, 0.5, 0.4) }
      );
    case 'Working':
      return picture(
        look,
        12,
        { x: 200, y: 214, size: 44 },
        268,
        (x) => 296 + 14 * Math.sin(x / 70 + 2),
        { plants: meadow(look, 0.9), rays: rays(200, 214) }
      );
    case 'Focus':
      return picture(
        look,
        18,
        { x: 276, y: low(look, 132), size: 24 },
        236,
        (x) => 306 - 146 * bump(x, 276, 92),
        { plants: meadow(look, 0.6, 0.5), wayUp: true }
      );
    default:
      return picture(
        look,
        7,
        { x: 292, y: 196, size: 34 },
        236,
        (x) => 278 + 26 * Math.sin(x / 74 + 0.4),
        { plants: meadow(look, 0.86) }
      );
  }
}
