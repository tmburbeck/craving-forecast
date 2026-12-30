import type { PlantKind, SalusLook } from '../types';
import { DayCurve } from './outlook';

export interface ShoreLandscapeLike {
  readonly curve: DayCurve;
  y(hour: number): number;
}

function fmt1(n: number): string {
  return Number(n.toFixed(1)).toString();
}

function fmt2(n: number): string {
  return Number(n.toFixed(2)).toString();
}

export function groundY(x: number): number {
  return 232 + 12 * Math.sin(x * 5.2 + 2.2);
}

export const LookText = {
  title: 'The look of Salus',
  lead: 'Same Salus, different view.',

  of(look: SalusLook): string {
    return look === 'Ocean' ? 'Ocean' : 'Garden';
  },
};

const WAVELET = 1000 / 26;
const REST = 190;

function shoreLine(yFn: (x: number) => number): string {
  const parts: string[] = [];
  for (let i = 0; i <= 260; i++) {
    const x = (i * 1000) / 260;
    parts.push(`${fmt1(x)} ${fmt1(yFn(x))}`);
  }
  return 'M' + parts.join('L');
}

function pod(x: number, y: number, length: number, degrees: number): string {
  const rad = (degrees * Math.PI) / 180;
  const sin = Math.sin(rad);
  const cos = Math.cos(rad);
  const at = (a: number, b: number) => `${fmt2(x + a * cos - b * sin)} ${fmt2(y + a * sin + b * cos)}`;
  return `M${at(0, 0)}Q${at(length * 0.5, -length * 0.42)} ${at(length, 0)}Q${at(length * 0.5, length * 0.42)} ${at(0, 0)}Z`;
}

export interface DrawnPlantParts {
  stem: string;
  leaves: string;
  lit: string;
  head: string;
}

/** The plants of the dunes: marram grass, sea oats and sea holly. */
export function drawShorePlant(kind: PlantKind, h: number): DrawnPlantParts {
  const blade = (foot: number, lean: number, tall: number, wide = 1.6) =>
    `M${fmt2(foot - wide)} 0Q${fmt2(foot + lean * 0.1)} ${fmt2(-tall * 0.72)} ${fmt2(foot + lean)} ${fmt2(-tall)}Q${fmt2(foot + lean * 0.32 + wide)} ${fmt2(-tall * 0.55)} ${fmt2(foot + wide)} 0Z`;

  if (kind === 'Grass') {
    const specs: [number, number, number][] = [
      [-6, -12, 0.62],
      [-3, 6, 0.95],
      [-1, 20, 0.86],
      [1, 34, 0.7],
      [3, 13, 1],
      [5, 46, 0.48],
    ];
    return {
      stem: '',
      leaves: specs.map(([f, l, t]) => blade(f, l, h * t)).join(''),
      lit: blade(1, 34, h * 0.7),
      head: '',
    };
  }

  if (kind === 'Leafy') {
    let pods = '';
    for (let i = 0; i < 7; i++) {
      const t = i / 6;
      const x = 3 + 17 * t * t;
      const y = -h * (0.68 + 0.3 * Math.sin(t * 1.7));
      const side = i % 2 === 0 ? 1 : -1;
      pods += pod(x, y, 13 - 4 * t, side * 30 + 58 + 24 * t);
    }
    return {
      stem: `M0 0C1 ${fmt2(-h * 0.4)} 0 ${fmt2(-h * 0.72)} 8 ${fmt2(-h * 0.95)}Q12 ${fmt2(-h * 1.01)} 20 ${fmt2(-h * 0.98)}`,
      leaves: pods + blade(-2, -20, h * 0.46) + blade(0, 24, h * 0.5) + blade(2, 36, h * 0.3),
      lit: blade(0, 24, h * 0.5),
      head: '',
    };
  }

  let spines = '';
  for (let i = 0; i < 3; i++) {
    const y = -h * (0.2 + 0.2 * i);
    const z = 1 - 0.2 * i;
    spines +=
      `M0 ${fmt2(y)}L${fmt2(-9 * z)} ${fmt2(y - 11 * z)}L${fmt2(-11 * z)} ${fmt2(y - 3 * z)}L${fmt2(-20 * z)} ${fmt2(y - 5 * z)}L${fmt2(-10 * z)} ${fmt2(y + 4 * z)}Z` +
      `M0 ${fmt2(y)}L${fmt2(9 * z)} ${fmt2(y - 11 * z)}L${fmt2(11 * z)} ${fmt2(y - 3 * z)}L${fmt2(20 * z)} ${fmt2(y - 5 * z)}L${fmt2(10 * z)} ${fmt2(y + 4 * z)}Z`;
  }
  const burstPts: string[] = [];
  for (let i = 0; i < 20; i++) {
    const angle = (i * Math.PI) / 10;
    const r = i % 2 === 0 ? 15 : 6.5;
    burstPts.push(`${fmt2(r * Math.sin(angle))} ${fmt2(-h - r * Math.cos(angle))}`);
  }
  return {
    stem: `M0 0C3 ${fmt2(-h * 0.35)} -4 ${fmt2(-h * 0.7)} 0 ${fmt2(-h)}`,
    leaves: spines,
    lit: '',
    head: 'M' + burstPts.join('L') + 'Z',
  };
}

export const Shore = {
  horizon: 128,

  ripple(x: number, length: number = WAVELET): number {
    return 4 * (1 - Math.abs(Math.sin((Math.PI * x) / length)));
  },

  y(day: ShoreLandscapeLike, hour: number): number {
    return REST - (REST - day.y(hour)) * 0.66;
  },

  water(day: ShoreLandscapeLike, row: number): string {
    const hours = day.curve.lastHour - DayCurve.firstHour;
    const calm = 1 - row / 9;
    return shoreLine((x) => {
      const clampedX = Math.max(0, Math.min(1, x / 1000));
      const swell = Shore.y(day, DayCurve.firstHour + clampedX * hours);
      return REST + row * 7.5 - (REST - swell) * calm - Shore.ripple(x + (row % 2) * (WAVELET / 2));
    });
  },

  sunY(along: number): number {
    const clamped = Math.max(0, Math.min(1, along));
    return Shore.horizon - 4 - 34 * Math.sin(Math.PI * clamped);
  },

  lean(day: ShoreLandscapeLike, hour: number): number {
    const deg = (Math.atan2(Shore.y(day, hour + 0.4) - Shore.y(day, hour - 0.4), 26) * 180) / Math.PI;
    return Math.max(-13, Math.min(13, deg));
  },

  foam: shoreLine((x) => groundY(x / 1000) - 3 - 3.5 * Math.sin(x / 31) - 2 * Math.sin(x / 13 + 1)),
  tide: shoreLine((x) => groundY(x / 1000) + 9 - 4 * Math.sin(x / 47 + 2) - 2 * Math.sin(x / 19)),

  hull: 'M5 34H40C38 41 34 43 29 43H15C10 43 7 40 5 34Z',
  mast: 'M21 34V3',
  mainSail: 'M23 5C33 14 37 23 37 31H23Z',
  jib: 'M19 9V31H8C11 23 15 15 19 9Z',

  headland: 'M0 70C16 60 26 48 44 46C62 44 78 50 92 58C104 64 112 67 120 70Z',
  tower: 'M50 46L52.5 17H59.500L62 46Z',
  lamp: 'M52.5 15V8H59.500V15Z',
  roof: 'M51 8L56 2L61 8Z',
  band: 'M51.7 27H60.300L60.9 34H51.100Z',

  gulls: 'M1 7Q6 1 11 7Q16 1 21 7M25 12Q28.5 8 32 12Q35.5 8 39 12',

  finds: [
    'M0 12L-8 3A8.5 8.5 0 0 1 8 3ZM0 12L-4.5 -.5M0 12V-3M0 12L4.5 -.5',
    'M0 -3L2.2 3.200L8.6 3.400L3.5 7.300L5.3 13.500L0 9.800L-5.3 13.500L-3.5 7.300L-8.6 3.400L-2.2 3.200Z',
    'M-9 10C-7 2 0 -1 5 2C9 5 7 10 2 10ZM-1 1.500C1 4 1 7 -1 10M-4.5 3.500C-3.5 6 -3.5 8 -4.5 10',
  ] as readonly string[],

  draw: drawShorePlant,
};
