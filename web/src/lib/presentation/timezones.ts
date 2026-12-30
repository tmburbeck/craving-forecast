/**
 * Browser IANA time-zone helpers replacing .NET `TimeZoneInfo.Local` and `TimeZones`.
 */

const HIDDEN_ZONES = new Set(['UTC', 'Etc/UTC', 'GMT', 'Local']);

/** Returns the browser's current IANA time-zone identifier (e.g. "America/Chicago"). */
export function localTimeZoneId(): string {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC';
  } catch {
    return 'UTC';
  }
}

/**
 * Computes the UTC offset in minutes for an IANA zone at `at` (e.g. -300 for CDT).
 * Returns `null` if the zone ID is unrecognized by `Intl.DateTimeFormat`.
 */
export function utcOffsetMinutes(zoneId: string, at: Date = new Date()): number | null {
  try {
    const parts = new Intl.DateTimeFormat('en-US', {
      timeZone: zoneId,
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      hourCycle: 'h23',
    }).formatToParts(at);

    const get = (type: string) => Number(parts.find((p) => p.type === type)?.value ?? 0);
    const asUtc = Date.UTC(
      get('year'),
      get('month') - 1,
      get('day'),
      get('hour'),
      get('minute'),
      get('second')
    );
    const refUtc = Date.UTC(
      at.getUTCFullYear(),
      at.getUTCMonth(),
      at.getUTCDate(),
      at.getUTCHours(),
      at.getUTCMinutes(),
      at.getUTCSeconds()
    );
    return Math.round((asUtc - refUtc) / 60000);
  } catch {
    return null;
  }
}

/** True when two IANA zones share the same UTC offset across winter and summer of the current year. */
function hasSameRules(a: string, b: string, year: number = new Date().getUTCFullYear()): boolean {
  const jan = new Date(Date.UTC(year, 0, 15, 12, 0, 0));
  const jul = new Date(Date.UTC(year, 6, 15, 12, 0, 0));
  const aJan = utcOffsetMinutes(a, jan);
  const bJan = utcOffsetMinutes(b, jan);
  const aJul = utcOffsetMinutes(a, jul);
  const bJul = utcOffsetMinutes(b, jul);
  return aJan !== null && aJan === bJan && aJul !== null && aJul === bJul;
}

export const TimeZones = {
  localId: localTimeZoneId,

  /** Returns the zone to move the account to, or `null` to leave it unchanged. */
  moveTo(account: string | null | undefined, deviceZone: string = localTimeZoneId()): string | null {
    if (!account || account === deviceZone) return null;
    if (HIDDEN_ZONES.has(deviceZone)) return null;
    if (hasSameRules(account, deviceZone)) return null;
    return deviceZone;
  },

  /** Two names can share a clock. Only a different current offset is worth telling someone about. */
  clockDiffers(account: string, deviceZone: string = localTimeZoneId(), now: Date = new Date()): boolean {
    const saved = utcOffsetMinutes(account, now);
    const device = utcOffsetMinutes(deviceZone, now);
    return saved === null || device === null || saved !== device;
  },
};

/** Local calendar date as `YYYY-MM-DD`, matching `DateOnly.FromDateTime(DateTime.Now)`. */
export function localDateKey(date: Date = new Date()): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, '0');
  const d = String(date.getDate()).padStart(2, '0');
  return `${y}-${m}-${d}`;
}

/** Parses `YYYY-MM-DD` into `{ year, month, day }` (1-indexed month). */
export function parseDateOnly(ymd: string): { year: number; month: number; day: number } {
  const [y, m, d] = ymd.split('-').map(Number);
  return { year: y || 1970, month: m || 1, day: d || 1 };
}
