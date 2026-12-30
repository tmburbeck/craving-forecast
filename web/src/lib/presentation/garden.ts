import type { DayLight, ForecastDto, PlantKind, SalusLook } from '../types';
import { DayCurve } from './outlook';
import { drawShorePlant, groundY } from './looks';

function fmt3(n: number): string {
  return Number(n.toFixed(3)).toString();
}

function fmt2(n: number): string {
  return Number(n.toFixed(2)).toString();
}

function fmt1(n: number): string {
  return Number(n.toFixed(1)).toString();
}

export interface Plant {
  x: number;
  shade: number;
  roomy: boolean;
  height: number;
  stem: string;
  leaves: string;
  lit: string;
  head: string;
}

function petal(length: number, width: number, degrees: number, cy: number): string {
  const rad = (degrees * Math.PI) / 180;
  const sin = Math.sin(rad);
  const cos = Math.cos(rad);
  const at = (x: number, y: number) => `${fmt3(x * cos - y * sin)} ${fmt3(cy + x * sin + y * cos)}`;
  return `M${at(0, 0)}C${at(length * 0.3, -width * 1.25)} ${at(length * 0.85, -width * 1.2)} ${at(length, 0)}C${at(length * 0.85, width * 1.2)} ${at(length * 0.3, width * 1.25)} ${at(0, 0)}Z`;
}

export function drawPlant(
  x: number,
  kind: PlantKind,
  h: number,
  shade: number,
  roomy: boolean = false,
  look: SalusLook = 'Garden'
): Plant {
  if (look === 'Ocean') {
    const parts = drawShorePlant(kind, h);
    return { x, shade, roomy, height: h, ...parts };
  }

  if (kind === 'Grass') {
    const blades = [-20, -9, 4, 15, 24]
      .map(
        (a) =>
          `M-2 0Q${fmt3(a * 0.2)} ${fmt3(-h * 0.6)} ${a} ${fmt3(-h * (1 - Math.abs(a) / 60))}Q${fmt3(a * 0.5 + 3)} ${fmt3(-h * 0.5)} 3 0Z`
      )
      .join('');
    return { x, shade, roomy, height: h, stem: '', leaves: blades, lit: '', head: '' };
  }

  let leaves = '';
  let lit = '';
  const pairs = Math.max(2, Math.round(h / 20));
  for (let i = 0; i < pairs; i++) {
    const y = -h * (0.18 + (0.62 * i) / pairs);
    const z = 1 - (0.5 * i) / pairs;
    const leaf = (side: number) =>
      `M0 ${fmt3(y)}Q${fmt3(side * 8 * z)} ${fmt3(y - 13 * z)} ${fmt3(side * 21 * z)} ${fmt3(y - 12 * z)}Q${fmt3(side * 14 * z)} ${fmt3(y + 3 * z)} 0 ${fmt3(y)}Z`;
    leaves += leaf(-1) + leaf(1);
    lit += leaf(1);
  }
  const head =
    kind === 'Flower'
      ? Array.from({ length: 6 }, (_, i) => petal(13, 7, i * 60, -h)).join('')
      : '';
  return {
    x,
    shade,
    roomy,
    height: h,
    stem: `M0 0C3 ${fmt3(-h * 0.35)} -4 ${fmt3(-h * 0.7)} 0 ${fmt3(-h)}`,
    leaves,
    lit,
    head,
  };
}

function landscapeLine(yFn: (x: number) => number): string {
  const pts: string[] = [];
  for (let i = 0; i <= 120; i++) {
    const x = i / 120;
    pts.push(`${fmt3(x * 1000)} ${fmt3(Math.round(yFn(x) * 10) / 10)}`);
  }
  return 'M' + pts.join('L');
}

const PLANT_SPECS: readonly [number, PlantKind, number][] = [
  [0.049, 'Leafy', 70],
  [0.104, 'Grass', 50],
  [0.174, 'Flower', 96],
  [0.236, 'Leafy', 84],
  [0.299, 'Grass', 60],
  [0.375, 'Leafy', 110],
  [0.444, 'Flower', 130],
  [0.5, 'Flower', 118],
  [0.556, 'Leafy', 90],
  [0.625, 'Grass', 60],
  [0.694, 'Leafy', 100],
  [0.75, 'Flower', 112],
  [0.819, 'Leafy', 76],
  [0.896, 'Grass', 56],
  [0.958, 'Leafy', 70],
];

const ROOMY_INDICES = new Set([1, 3, 6, 8, 12]);

function buildPlants(look: SalusLook): Plant[] {
  return PLANT_SPECS.map(([x, kind, h], i) =>
    drawPlant(x, kind, h, (i % 2) + 1, ROOMY_INDICES.has(i), look)
  );
}

const EXAMPLE_PULLS = [
  0.1, 0.12, 0.15, 0.2, 0.25, 0.28, 0.3, 0.35, 0.6, 0.85, 0.8, 0.45, 0.4, 0.6, 0.7, 0.4, 0.2, 0.1,
];

export class DayLandscape {
  static readonly width = 1000;
  static readonly height = 300;

  static readonly farHill = landscapeLine((x) => 118 + 20 * Math.sin(x * 10.5 + 3.4));
  static readonly backHill = landscapeLine((x) => 136 + 26 * Math.sin(x * 6.6 + 1.1));
  static readonly frontHill = landscapeLine(groundY);

  static readonly treeShape =
    'M14 38C5 31 8 14 14 6C20 14 23 31 14 38ZM28 39C17 31 20 11 28 0C36 11 39 31 28 39ZM42 39C35 34 37 21 42 14C47 21 49 34 42 39ZM52 40C47 36 48 28 52 23C56 28 57 36 52 40Z';
  static readonly rootShape = 'M0 0Q-4 5 3 14M0 5Q9 12 17 14M0 8Q-10 14 -15 15';

  static readonly trees: readonly { x: number; roomy: boolean }[] = [
    { x: 0.145, roomy: false },
    { x: 0.33, roomy: true },
    { x: 0.61, roomy: false },
    { x: 0.9, roomy: false },
  ];

  static readonly plants: readonly Plant[] = buildPlants('Garden');
  private static readonly dunePlants: readonly Plant[] = buildPlants('Ocean');

  static plantsOf(look: SalusLook): readonly Plant[] {
    return look === 'Ocean' ? DayLandscape.dunePlants : DayLandscape.plants;
  }

  static readonly example: ForecastDto = {
    date: '2026-01-01',
    day: 1,
    phase: '',
    ceiling: 0,
    personalShare: 0,
    archetypes: [],
    contextFactors: [],
    rules: [],
    zones: [],
    hours: EXAMPLE_PULLS.map((pull, i) => ({
      hour: DayCurve.firstHour + i,
      risk: pull,
      baseline: pull,
      personalWeight: 0,
      context: 'Slump',
      ownLevel: 0,
      ownCount: 0,
    })),
    nextNudge: null,
  };

  readonly curve: DayCurve;
  readonly ridge: string;
  private readonly _tall: number;

  constructor(forecast: ForecastDto) {
    this.curve = new DayCurve(forecast);
    const steps = (this.curve.lastHour - DayCurve.firstHour) * 2;
    let maxH = 0.01;
    for (let i = 0; i < steps; i++) {
      const h = this.curve.height(DayCurve.firstHour + i / 2);
      if (h > maxH) maxH = h;
    }
    this._tall = Math.min(165, 103 / maxH);
    this.ridge = landscapeLine((x) =>
      this.y(DayCurve.firstHour + x * (this.curve.lastHour - DayCurve.firstHour))
    );
  }

  y(hour: number): number {
    return 188 - this.curve.height(hour) * this._tall;
  }

  opened(hour: number, x: number): number {
    const t = Math.max(0, Math.min(1, (this.curve.place(hour) - DayCurve.firstHour - x * 18 + 1.6) / 1.8));
    return t * t * (3 - 2 * t);
  }

  static lightAt(hour: number): DayLight {
    const h = ((hour % 24) + 24) % 24;
    if (h < 5) return 'Night';
    if (h < 9) return 'Dawn';
    if (h < 16.5) return 'Day';
    if (h < 20) return 'Dusk';
    return 'Night';
  }

  static ground(x: number): number {
    return groundY(x);
  }

  static closed(line: string): string {
    return line + 'V300H0Z';
  }
}

export const PatternLand = {
  height: 200,
  backHill: 'M0 120C180 70 300 70 420 96S760 60 1000 104',
  times: [
    { name: 'Morning', hour: 9 },
    { name: 'Afternoon', hour: 14.5 },
    { name: 'Evening', hour: 19 },
    { name: 'Late', hour: 22.6 },
  ] as readonly { name: string; hour: number }[],

  ridge(hills: DayCurve): string {
    const heights: number[] = [];
    for (let i = 0; i <= 100; i++) {
      heights.push(hills.height(DayCurve.firstHour + (i / 100) * (hills.lastHour - DayCurve.firstHour)));
    }
    const maxH = Math.max(...heights, 0.0001);
    const tall = Math.min(260, 165 / maxH);
    return (
      'M' +
      heights
        .map((h, i) => `${i * 10} ${fmt2(186 - tall * h + 5 * Math.sin(i * 0.11 + 1))}`)
        .join('L')
    );
  },

  closed(line: string): string {
    return line + 'V200H0Z';
  },
};

export class Swell {
  static readonly breath = 4;
  static readonly back = new Swell(380, 20, 1.1, 5, 0.46, 13, 34);
  static readonly middle = new Swell(460, 18, 2.6, 6, 0.54, -17, 27);
  static readonly front = new Swell(550, 14, 4, 9, 0.64, 21, 17);

  constructor(
    readonly length: number,
    private readonly tall: number,
    private readonly from: number,
    readonly lines: number,
    readonly top: number,
    private readonly pace: number,
    private readonly rise: number
  ) {}

  fade(line: number): number {
    return 0.46 * (1 - line / this.lines);
  }

  crest(width: number = 3200): string {
    const count = Math.ceil(width / 10) + 1;
    const pts: string[] = [];
    for (let i = 0; i < count; i++) {
      const x = i * 10;
      const turn = (x / this.length) * Math.PI * 2;
      const y = 40 + this.tall * Math.sin(turn + this.from) + this.tall * 0.35 * Math.sin(2 * turn + this.from * 1.6);
      pts.push(`${x} ${fmt1(y)}`);
    }
    return 'M' + pts.join('L');
  }

  at(seconds: number): { left: number; up: number } {
    const along = (seconds / this.pace) % 1;
    return {
      left: (along < 0 ? along + 1 : along) * this.length,
      up: this.rise * Swell.breathed(seconds),
    };
  }

  static breathed(seconds: number): number {
    return (1 - Math.cos((seconds / Swell.breath) * Math.PI)) / 2;
  }

  static breathingIn(seconds: number): boolean {
    return seconds % (Swell.breath * 2) < Swell.breath;
  }
}
