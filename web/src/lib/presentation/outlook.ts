import type { ForecastDto, HourDto, RiskLevel, ZoneDto } from '../types';
import { localDateKey } from './timezones';
import { Risk, TimeText, TodayText, TriggerLabels } from './wording';

export interface Outlook {
  now: RiskLevel;
  inZone: boolean;
  status: string;
  headline: string;
  detail: string;
}

export interface WindowCard {
  title: string;
  when: string;
  ideas: readonly string[];
  later: string | null;
  next: boolean;
  line(fromQuiz: boolean): string | null;
}

function makeWindowCard(
  title: string,
  when: string,
  ideas: readonly string[],
  later: string | null,
  next: boolean = false
): WindowCard {
  return {
    title,
    when,
    ideas,
    later,
    next,
    line(fromQuiz: boolean): string | null {
      return next ? title : later !== null || fromQuiz ? TodayText.more : null;
    },
  };
}

function covers(z: ZoneDto, hour: number): boolean {
  if (z.startHour <= z.endHour) {
    return (
      (hour >= z.startHour && hour <= z.endHour) ||
      (hour + 24 >= z.startHour && hour + 24 <= z.endHour)
    );
  }
  return hour >= z.startHour || hour <= z.endHour;
}

function partOfDay(z: ZoneDto): string {
  const h = ((z.startHour % 24) + 24) % 24;
  if (h < 5) return 'late-night';
  if (h < 12) return 'morning';
  if (h < 17) return 'afternoon';
  if (h < 21) return 'evening';
  return 'late-evening';
}

function currentZone(f: ForecastDto, localNow: Date): ZoneDto | null {
  if (f.date !== localDateKey(localNow)) return null;
  const hour = localNow.getHours();
  return f.zones.find((z) => covers(z, hour)) ?? null;
}

function tonightZones(f: ForecastDto, localNow: Date): ZoneDto[] {
  if (f.date !== localDateKey(localNow) || localNow.getHours() < 12) return [];
  const awake = new Set(f.hours.filter((h) => h.baseline > 0).map((h) => h.hour));
  return f.zones
    .filter((z) => {
      if (z.startHour >= 12) return false;
      for (let h = 0; h <= z.startHour; h++) {
        if (!awake.has(h)) return false;
      }
      return true;
    })
    .map((z) => ({ ...z, startHour: z.startHour + 24, endHour: z.endHour + 24 }));
}

function aheadZones(f: ForecastDto, localNow: Date): ZoneDto[] {
  const isToday = f.date === localDateKey(localNow);
  const hour = localNow.getHours();
  const base = f.zones.filter((z) => !isToday || z.startHour > hour);
  return [...base, ...tonightZones(f, localNow)].sort((a, b) => a.startHour - b.startHour);
}

function laterText(zones: ZoneDto[]): string | null {
  if (zones.length === 0) return null;
  const texts = zones.map((z) => `${partOfDay(z)}, ${TimeText.span(z.startHour, z.endHour + 1)}`);
  return `Later today: ${texts.join('; ')}.`;
}

export const OutlookBuilder = {
  covers,
  partOfDay,

  for(f: ForecastDto, localNow: Date = new Date(), nudgesOn: boolean = false): Outlook {
    const isToday = f.date === localDateKey(localNow);
    const hour = localNow.getHours();
    const risk = isToday ? (f.hours.find((h) => h.hour === hour)?.risk ?? 0) : 0;

    const current = currentZone(f, localNow);
    if (current) {
      return {
        now: 'Danger',
        inZone: true,
        status: 'Right now · Craving window',
        headline: `Your ${partOfDay(current)} window`,
        detail: `${TriggerLabels.ofZone(current)} tends to hit now, until about ${TimeText.hour(current.endHour + 1)}. If you're hungry, eat.`,
      };
    }

    const level: RiskLevel = Risk.level(risk) === 'Calm' ? 'Calm' : 'Watch';
    const status = level === 'Calm' ? 'Right now · Calm' : 'Right now · Watch';
    const next = aheadZones(f, localNow)[0];
    if (!next) {
      return {
        now: level,
        inZone: false,
        status,
        headline: 'Quiet for the rest of today',
        detail: 'No craving windows left. Check in any time.',
      };
    }

    const n = f.nextNudge;
    const nudge =
      nudgesOn && n && ((n.zone.startHour % 24) + 24) % 24 === ((next.startHour % 24) + 24) % 24
        ? ` A nudge is set for ${TimeText.clock(n.sendAt)}.`
        : '';

    return {
      now: level,
      inZone: false,
      status,
      headline: `${level === 'Calm' ? 'Quiet' : 'Mostly quiet'} until about ${TimeText.hour(next.startHour)}`,
      detail: `Then your ${partOfDay(next)} window. ${TriggerLabels.ofZone(next)} usually hits around then.${nudge}`,
    };
  },

  at(f: ForecastDto, hour: number): { headline: string; detail: string } {
    const h = ((hour % 24) + 24) % 24;
    const around = TimeText.around(h);
    const zone = f.zones.find((z) => covers(z, h));
    if (zone) {
      return {
        headline: `Your ${partOfDay(zone)} window`,
        detail: `${TriggerLabels.ofZone(zone)} often shows up around ${around}. If you're hungry, eat.`,
      };
    }
    const risk = f.hours.find((x) => x.hour === h)?.risk ?? 0;
    return Risk.level(risk) === 'Calm'
      ? { headline: 'An easy stretch', detail: `Usually quiet around ${around}.` }
      : { headline: 'A little pull', detail: `You might notice something around ${around}.` };
  },

  cardFor(f: ForecastDto, localNow: Date = new Date()): WindowCard {
    const later = aheadZones(f, localNow);
    const current = currentZone(f, localNow);
    if (current) {
      return makeWindowCard(
        `You're in your ${partOfDay(current)} window`,
        `It usually eases around ${TimeText.hour(current.endHour + 1)}.`,
        [],
        laterText(later)
      );
    }
    if (later.length === 0) {
      return makeWindowCard(OutlookBuilder.withoutNudge(f, localNow), 'Check in any time.', [], null);
    }

    const next = later[0];
    const n = f.nextNudge;
    const ideas =
      n && ((n.zone.startHour % 24) + 24) % 24 === ((next.startHour % 24) + 24) % 24 ? n.tips : [];
    return makeWindowCard(
      `Your ${partOfDay(next)} window is next`,
      `Around ${TimeText.span(next.startHour, next.endHour + 1)}. ${TriggerLabels.ofZone(next)}.`,
      ideas,
      laterText(later.slice(1)),
      true
    );
  },

  withoutNudge(f: ForecastDto, localNow: Date = new Date()): string {
    const hour = localNow.getHours();
    const next = f.zones
      .filter((z) => z.startHour > hour)
      .sort((a, b) => a.startHour - b.startHour)[0];
    if (next) return `Next craving window at ${TimeText.hour(next.startHour)}`;
    if (f.zones.some((z) => covers(z, hour))) return 'No more craving windows after this one';
    return 'No more craving windows today';
  },
};

/**
 * The forecast as a smooth line through the day, for drawing.
 */
export class DayCurve {
  static readonly firstHour = 6;

  private readonly _y: number[];
  private readonly _slope: number[];

  constructor(f: ForecastDto) {
    const byHour = new Map<number, number>();
    for (const h of f.hours) byHour.set(h.hour, h.risk);

    let count = 18;
    for (let i = 18; i < 24; i++) {
      if ((byHour.get((DayCurve.firstHour + i) % 24) ?? 0) >= Risk.watchThreshold) {
        count = i + 1;
      }
    }

    const raw: number[] = [];
    for (let i = 0; i < count; i++) {
      const v = byHour.get((DayCurve.firstHour + i) % 24) ?? 0;
      raw.push(Math.max(0, Math.min(1, v)));
    }
    this._y = DayCurve.soften(DayCurve.soften(raw));

    this._slope = new Array<number>(count).fill(0);
    for (let i = 1; i < count - 1; i++) {
      const before = this._y[i] - this._y[i - 1];
      const after = this._y[i + 1] - this._y[i];
      this._slope[i] =
        before * after <= 0
          ? 0
          : Math.sign(before) *
            Math.min(Math.abs(before + after) / 2, 3 * Math.min(Math.abs(before), Math.abs(after)));
    }
  }

  private static soften(y: number[]): number[] {
    return y.map((v, i) => (y[Math.max(i - 1, 0)] + 2 * v + y[Math.min(i + 1, y.length - 1)]) / 4);
  }

  get lastHour(): number {
    return DayCurve.firstHour + this._y.length;
  }

  place(hour: number): number {
    return Math.max(DayCurve.firstHour, Math.min(this.lastHour, hour));
  }

  along(hour: number): number {
    return (this.place(hour) - DayCurve.firstHour) / this._y.length;
  }

  height(hour: number): number {
    const x = Math.max(0, Math.min(this._y.length - 1, hour - DayCurve.firstHour - 0.5));
    const i = Math.min(Math.floor(x), this._y.length - 2);
    const t = x - i;
    const t2 = t * t;
    const t3 = t2 * t;
    return (
      (2 * t3 - 3 * t2 + 1) * this._y[i] +
      (t3 - 2 * t2 + t) * this._slope[i] +
      (3 * t2 - 2 * t3) * this._y[i + 1] +
      (t3 - t2) * this._slope[i + 1]
    );
  }
}

// ---------- Noticing (Insights in sentences) ----------

export interface Noticed {
  title: string;
  detail: string;
}

export interface NoticingResult {
  summary: string;
  main: Noticed;
  foundCravings: boolean;
  more: Noticed[];
}

interface DayPartRule {
  plural: string;
  during: string;
  covers: (h: number) => boolean;
}

const NOTICING_PARTS: readonly DayPartRule[] = [
  { plural: 'Mornings', during: 'in the morning', covers: (h) => h >= 5 && h < 12 },
  { plural: 'Afternoons', during: 'in the afternoon', covers: (h) => h >= 12 && h < 17 },
  { plural: 'Evenings', during: 'in the evening', covers: (h) => h >= 17 && h < 21 },
  { plural: 'Late evenings', during: 'in the late evening', covers: (h) => h >= 21 },
  { plural: 'Late nights', during: 'late at night', covers: (h) => h < 5 },
];

function joinAnd(items: string[]): string {
  if (items.length < 2) return items.join('');
  return `${items.slice(0, -1).join(', ')} and ${items[items.length - 1]}`;
}

function partNames(parts: DayPartRule[]): string {
  return joinAnd(parts.map((p, i) => (i === 0 ? p.plural : p.plural.toLowerCase())));
}

export const Noticing = {
  enough: 7,
  firstDay: 4,

  knows(f: ForecastDto, h: HourDto): boolean {
    return f.day >= Noticing.firstDay && h.ownCount >= Noticing.enough;
  },

  hills(f: ForecastDto): DayCurve {
    return new DayCurve({
      ...f,
      hours: f.hours.map((h) => ({ ...h, risk: Noticing.knows(f, h) ? h.ownLevel : 0.15 })),
    });
  },

  from(f: ForecastDto): NoticingResult {
    const strongThreshold = 0.5;
    const quietThreshold = 0.35;

    const strong: { part: DayPartRule; peak: HourDto }[] = [];
    const some: DayPartRule[] = [];
    const quiet: DayPartRule[] = [];
    const guesses: DayPartRule[] = [];

    for (const part of NOTICING_PARTS) {
      const hours = f.hours.filter((h) => part.covers(h.hour));
      const known = hours.filter((h) => Noticing.knows(f, h));
      if (known.length === 0) {
        if (hours.filter((h) => h.baseline > 0).length >= 2) guesses.push(part);
        continue;
      }
      const peak = known.reduce((best, cur) => (cur.ownLevel > best.ownLevel ? cur : best), known[0]);
      if (peak.ownLevel >= strongThreshold) strong.push({ part, peak });
      else if (peak.ownLevel <= quietThreshold) quiet.push(part);
      else some.push(part);
    }

    let main: Noticed;
    if (strong.length > 0) {
      const strongest = strong.reduce((best, cur) =>
        cur.peak.ownLevel > best.peak.ownLevel ? cur : best
      );
      main = {
        title:
          strong.length > 2 && some.length + quiet.length + guesses.length === 0
            ? 'Cravings can show up for you at any time of day.'
            : `Cravings tend to show up for you ${joinAnd(strong.map((s) => s.part.during))}.`,
        detail: `That comes from your own check-ins. The pull is usually strongest around ${TimeText.hour(strongest.peak.hour)}. If you're hungry then, eat.`,
      };
    } else if (guesses.length === 0 && some.length + quiet.length > 0) {
      main = {
        title: 'No part of your day has a strong pull.',
        detail: 'That comes from your own check-ins.',
      };
    } else {
      main = {
        title: 'Salus is still learning your days.',
        detail:
          "It takes several check-ins around the same time of day before Salus calls something a pattern. There's no hurry.",
      };
    }

    const more: Noticed[] = [];
    if (some.length > 0) {
      more.push({
        title: `${partNames(some)} tend to bring a little pull.`,
        detail: 'Your check-ins put them in the middle: there, but not strong.',
      });
    }
    if (quiet.length > 0) {
      more.push({
        title: `${partNames(quiet)} tend to be quiet for you.`,
        detail: 'Your check-ins and answers show little pull then.',
      });
    }
    if (guesses.length > 0 && strong.length + some.length + quiet.length > 0) {
      more.push({
        title: `${partNames(guesses)} are still a guess.`,
        detail: "Salus doesn't have enough check-ins to say, so it goes mostly by your quiz.",
      });
    }

    const dropped = f.rules.filter((r) => r.phasedOut).map((r) => r.name);
    if (dropped.length > 0) {
      more.push({
        title: "Some early guesses didn't fit.",
        detail: `Your answers showed they were off, so Salus let them go: ${dropped.join('; ')}.`,
      });
    }

    const summary =
      f.personalShare < 0.1
        ? "Today's forecast comes mostly from your quiz. Check-ins make it yours."
        : f.personalShare < 0.5
          ? 'Your check-ins are starting to shape the forecast.'
          : 'Your check-ins now shape most of the forecast.';

    return { summary, main, foundCravings: strong.length > 0, more };
  },
};

// ---------- Clock (for painted check-in screens) ----------

function fmt2(n: number): string {
  return Number(n.toFixed(2)).toString();
}

export const Clock = {
  get hour(): number {
    const now = new Date();
    return now.getHours() + now.getMinutes() / 60;
  },
  get text(): string {
    return fmt2(Clock.hour);
  },
  get along(): string {
    const clamped = Math.max(0, Math.min(1, (Clock.hour - 6) / 18));
    return fmt2(clamped);
  },
  get golden(): string {
    const h = Clock.hour;
    return fmt2(h >= 5 && h < 16.2 ? 16.2 : h);
  },
};
