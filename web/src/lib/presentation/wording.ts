import type {
  BodyFeeling,
  Cue,
  DayPart,
  FollowUpAnswer,
  ForecastDto,
  Help,
  HelpingDto,
  LoopChoice,
  MealMoment,
  Mood,
  NotificationChoices,
  RiskLevel,
  SleepQuality,
  Trigger,
  ZoneDto,
} from '../types';
import { parseDateOnly } from './timezones';

const MONTH_NAMES = [
  'January',
  'February',
  'March',
  'April',
  'May',
  'June',
  'July',
  'August',
  'September',
  'October',
  'November',
  'December',
];

export const Notes = {
  hunger: "Salus won't ask you to resist physical hunger. If you're hungry, eat.",
  ready: "Sounds like your body's ready for some food.",
  enjoy: "Sounds like your body's ready for some food. Enjoy it.",
  whatever: 'Have whatever sounds good.',
};

export const TodayText = {
  explore: 'Explore',
  more: 'More about today',
  tip: 'Something good to know',
  fullness: 'Hungry, full or in between?',
  headsUps: 'Heads-ups before cravings',
  headsUpsBody: 'One idea 30 minutes before each craving window, and one note in the evening.',
  fromQuiz: "Today's hills come from your quiz. They take your shape as you check in.",
};

export const TriggerLabels = {
  all: {
    Slump: 'Afternoon energy slump',
    Stress: 'Stressed after work',
    Tv: 'Watching TV / scrolling',
    Sleep: 'Slept poorly',
    Bored: 'Bored at home',
    Gap: 'Long gap since eating',
    Social: 'Social / eating out',
    Late: 'Late night, worn out',
  } as Record<Trigger, string>,

  of(trigger: Trigger): string {
    return TriggerLabels.all[trigger];
  },

  ofZone(z: ZoneDto): string {
    const h = ((z.startHour % 24) + 24) % 24;
    if (z.context === 'Slump' && (h < 12 || h >= 18)) return 'An energy slump';
    if (z.context === 'Late' && h >= 5 && h < 17) return 'End of your day, worn out';
    return TriggerLabels.all[z.context];
  },
};

export const ZONE_THRESHOLD = 0.55;

export const Risk = {
  watchThreshold: 0.35,
  dangerThreshold: ZONE_THRESHOLD,

  level(risk: number): RiskLevel {
    return risk >= ZONE_THRESHOLD ? 'Danger' : risk >= Risk.watchThreshold ? 'Watch' : 'Calm';
  },
};

export const TimeText = {
  /** "3 PM", "12 AM", with a non-breaking space so a headline never wraps between "3" and "PM". */
  hour(hour: number): string {
    const h = ((hour % 24) + 24) % 24;
    const h12 = h % 12 === 0 ? 12 : h % 12;
    return `${h12}\u00A0${h < 12 ? 'AM' : 'PM'}`;
  },

  /** "December 14–20", or "December 28 – January 3" across two months. */
  days(fromYmd: string, toYmd: string): string {
    const from = parseDateOnly(fromYmd);
    const to = parseDateOnly(toYmd);
    const fmt = (d: { month: number; day: number }) => `${MONTH_NAMES[d.month - 1]} ${d.day}`;
    return from.month === to.month ? `${fmt(from)}–${to.day}` : `${fmt(from)} – ${fmt(to)}`;
  },

  /** "3p", "12a": for chart axes. */
  shortHour(hour: number): string {
    const h = ((hour % 24) + 24) % 24;
    const h12 = h % 12 === 0 ? 12 : h % 12;
    return `${h12}${h < 12 ? 'a' : 'p'}`;
  },

  /** "3 in the afternoon", "noon": for sentences. */
  around(hour: number): string {
    const h = ((hour % 24) + 24) % 24;
    if (h === 0) return 'midnight';
    if (h === 12) return 'noon';
    const part =
      h < 12 ? 'in the morning' : h < 18 ? 'in the afternoon' : h < 21 ? 'in the evening' : 'at night';
    return `${h % 12}\u00A0${part}`;
  },

  /** "3 to 5 PM", "11 AM to 1 PM". */
  span(from: number, to: number): string {
    const start = TimeText.hour(from);
    const end = TimeText.hour(to);
    return `${start.slice(-2) === end.slice(-2) ? start.slice(0, -3) : start} to ${end}`;
  },

  /** Formats an ISO timestamp or Date in local time as `h:mm AM/PM` with a non-breaking space. */
  clock(time: string | Date): string {
    const d = typeof time === 'string' ? new Date(time) : time;
    const h = d.getHours();
    const h12 = h % 12 === 0 ? 12 : h % 12;
    const min = String(d.getMinutes()).padStart(2, '0');
    return `${h12}:${min}\u00A0${h < 12 ? 'AM' : 'PM'}`;
  },
};

export const Replies = {
  sleep(answer: SleepQuality): string {
    return answer === 'Poor'
      ? 'Thanks. Cravings may feel stronger today, so go easy on yourself.'
      : 'Thanks. Forecast updated.';
  },
  failed: "That didn't go through. Check your connection and try again.",
};

export const SleepText = {
  askFrom: 4,

  /** When to ask on the day of this forecast. Someone up through the night waits until they wake. */
  askFromOn(f: ForecastDto): number {
    const awake = new Set(f.hours.filter((h) => h.baseline > 0).map((h) => h.hour));
    if (!awake.has(SleepText.askFrom) || !awake.has(SleepText.askFrom - 1)) return SleepText.askFrom;
    for (let h = SleepText.askFrom; h < 24; h++) {
      if (awake.has(h) && !awake.has(h - 1)) return h;
    }
    return SleepText.askFrom;
  },

  noAnswer: 'no answer yet',
  why: "A panel of sleep researchers suggests seven hours or more a night for adults, and found six or fewer isn't enough. There's no need to work out the hours: your own sense of the night is fine.",
  kind: 'A short night happens to everyone.',
  sourceUrl: 'https://pmc.ncbi.nlm.nih.gov/articles/PMC4434546/',
  answers: ['Good', 'Ok', 'Poor'] as readonly SleepQuality[],

  of(sleep: SleepQuality): string {
    switch (sleep) {
      case 'Good':
        return 'Rested';
      case 'Ok':
        return 'A bit short';
      default:
        return 'Short';
    }
  },
};

export const LoopText = {
  askTitle: 'Can Salus remember your answers?',
  askBody:
    "Whether you're hungry, how hungry or full you feel, how you're feeling, what you choose after the wave, how it felt later, and what helped. Checking in works the same either way.",
  askSmall: "They're never sold or used for ads, and you can stop and erase them any time in Insights.",
  askAgain:
    'You said yes before, and the list has grown since. The newest part is how hungry or full you feel. Saying no also erases what Salus kept.',

  keptBefore:
    "Salus still has your earlier answers. The list has grown since, most recently with how hungry or full you feel, so it isn't keeping anything new until you decide.",
  keptOn:
    'Salus remembers whether you were hungry, how hungry or full you felt, how you were feeling, what you chose after the wave, how it felt later, and what helped.',
  keptOff:
    "Salus isn't keeping your hunger or fullness answers, how you're feeling, what you choose after the wave, how it felt later, or what helped. Stressed and bored are still saved as tags if you pick them.",

  choices: {
    Ate: 'Eat it and enjoy it',
    Waited: 'Wait a little',
    Skipped: 'Not this time',
  } as Record<LoopChoice, string>,

  question(choice: LoopChoice): string {
    return choice === 'Ate'
      ? 'Compared with what you expected, how did it feel?'
      : "How's the craving now?";
  },

  answer(answer: FollowUpAnswer): string {
    switch (answer) {
      case 'Better':
        return 'Better';
      case 'Same':
        return 'About the same';
      case 'NotAsGood':
        return 'Not as good';
      case 'NotSure':
        return 'Not sure';
      case 'Stronger':
        return 'Stronger';
      case 'Weaker':
        return 'Weaker';
      default:
        return 'Skip';
    }
  },

  thanks(answer: FollowUpAnswer): string | null {
    switch (answer) {
      case 'Passed':
        return null;
      case 'Stronger':
        return "Noticed. Thanks. If you're hungry, eat.";
      default:
        return 'Noticed. Thanks.';
    }
  },
};

function lowerFirst(text: string): string {
  if (text.length > 1 && text[0] >= 'A' && text[0] <= 'Z' && !(text[1] >= 'A' && text[1] <= 'Z')) {
    return text[0].toLowerCase() + text.slice(1);
  }
  return text;
}

export const HelpText = {
  title: "What's been helping",
  cravings: 'When a craving came',
  eating: 'When you ate',
  small: "From your own answers over the last three months. If you're hungry, eat.",
  optional: 'Optional. Salus remembers it for your list in Insights.',

  question(choice: LoopChoice): string {
    return choice === 'Ate' ? 'What made it feel good?' : 'What helped?';
  },

  of(help: Help): string {
    switch (help) {
      case 'WhatIWanted':
        return 'Having what I really wanted';
      case 'NoRush':
        return 'Taking my time';
      case 'Company':
        return 'Good company';
      case 'InTime':
        return 'Eating before I was very hungry';
      case 'Time':
        return 'A little time';
      case 'Moving':
        return 'Moving or fresh air';
      case 'Talking':
        return 'Talking to someone';
      case 'Hobby':
        return 'Music, a book or a hobby';
      case 'Rest':
        return 'A rest';
      default:
        return 'Eating something';
    }
  },

  before(choice: LoopChoice, helping: HelpingDto | null | undefined): string | null {
    if (choice === 'Ate') {
      const good = helping?.eating?.[0];
      return good ? `This has felt good before: ${lowerFirst(good)}.` : null;
    }
    const helped = helping?.cravings?.[0];
    return helped ? `This has helped before: ${lowerFirst(helped)}. If you're hungry, eat.` : null;
  },
};

export const CueText = {
  soundsLikeHunger: "That can be hunger. If you're hungry, eat.",
  lastAte: 'When did you last eat?',

  of(cue: Cue): string {
    switch (cue) {
      case 'SeeingFood':
        return 'Seeing or smelling food';
      case 'Tv':
        return 'TV or scrolling';
      case 'Social':
        return 'Other people';
      case 'ClockTime':
        return 'The usual time';
      case 'Growling':
        return 'Growling stomach';
      case 'LowEnergy':
        return 'Low energy';
      case 'LongGap':
        return 'A while since eating';
      case 'PoorSleep':
        return 'Slept poorly';
      default:
        return 'Up late';
    }
  },

  ofMood(mood: Mood): string {
    return mood;
  },
};

export const AnswersText = {
  title: 'Your quiz answers',
  lead: 'Tap anything that has changed, such as your hours or your shift. What Salus has learned from your check-ins stays.',
  offer: 'Has something changed, such as your hours or your shift?',
  save: 'Save changes',
  saved: 'Saved. Your forecast follows your new answers.',
  sameHour: "Pick a bedtime that's different from when you wake up.",
  pickOne: 'Pick at least one.',

  short(key: string): string {
    switch (key) {
      case 'wake':
        return 'Wake up';
      case 'bed':
        return 'Go to bed';
      case 'sched':
        return 'Work';
      case 'meal':
        return 'Largest meal';
      case 'graze':
        return 'What brings on grazing';
      case 'skip':
        return 'Meal you skip most';
      case 'triggers':
        return 'When cravings show up';
      case 'type':
        return 'What you reach for';
      default:
        return 'What helps';
    }
  },

  place(zoneId: string): string {
    const parts = zoneId.split('/');
    return parts[parts.length - 1].replaceAll('_', ' ');
  },

  newZone(zoneId: string): string {
    return zoneId.includes('/')
      ? `Salus now follows the time in ${AnswersText.place(zoneId)}. Your patterns came with you.`
      : 'Salus now follows the time where you are. Your patterns came with you.';
  },
};

export const GoTos = {
  most: 10,
  longest: 40,
  tidy(typed: Iterable<string>): string[] {
    const seen = new Set<string>();
    const out: string[] = [];
    for (const raw of typed) {
      const cleaned = raw.trim().replace(/\s+/g, ' ').replace(/[. ]+$/, '');
      if (!cleaned) continue;
      const key = cleaned.toLowerCase();
      if (!seen.has(key)) {
        seen.add(key);
        out.push(cleaned);
      }
    }
    return out;
  },
};

export const GoToText = {
  title: 'Your go-tos',
  lead: 'Add foods and activities you enjoy. Salus suggests them first in its heads-ups, in your words. A few of each is plenty.',
  offer: 'Foods and activities you enjoy, for Salus to suggest in its heads-ups.',
  foods: 'Foods you enjoy',
  foodsExample: 'Toast with peanut butter',
  activities: 'Things you like to do',
  activitiesExample: 'A walk around the block',
  addYours: 'Add your own ideas',
  privacy: 'They can show on your lock screen, so leave out anything private.',
  full: "That's as many as Salus keeps here. Remove one to add another.",
};

export const AccountText = {
  title: 'Your account',
  link: 'Your data and password',
  dataTitle: 'Download your data',
  dataLead:
    'Everything Salus keeps about you, in one file. It opens in any text app, and other apps can read it too.',
  dataCare: 'It holds your check-ins and answers, so keep it somewhere private.',
  download: 'Download my data',
  passwordTitle: 'Change your password',
  passwordLead: 'Your other devices will ask you to sign in again within the hour.',
  current: 'Current password',
  newPassword: 'New password',
  hint: 'At least 10 characters. A short phrase is easy to remember.',
  save: 'Save new password',
  saved: "Password changed. You're still signed in here.",
  needCurrent: 'Enter your current password.',
  tooShort: 'Use at least 10 characters.',
  shortest: 10,
};

export function isPausedAt(c: NotificationChoices | null | undefined, at: string | Date): boolean {
  if (!c?.pausedUntil) return false;
  const untilMs = new Date(c.pausedUntil).getTime();
  const atMs = typeof at === 'string' ? new Date(at).getTime() : at.getTime();
  return atMs < untilMs;
}

export function sendsHeadsUp(c: NotificationChoices | null | undefined, at: string | Date): boolean {
  if (!c) return true;
  return c.headsUps && !isPausedAt(c, at);
}

export function sendsCheckout(c: NotificationChoices | null | undefined, at: string | Date): boolean {
  if (!c) return true;
  return c.checkout && !isPausedAt(c, at);
}

export const ChoicesText = {
  title: 'What Salus sends you',
  headsUps: 'Before craving windows',
  checkout: 'Evening checkout',
  pause: 'Pause for a day',
  resume: 'Turn back on now',

  expect(c: NotificationChoices | null | undefined, now: Date = new Date()): string {
    if (c && isPausedAt(c, now)) return 'Paused for now.';
    if (c && !c.headsUps && !c.checkout) return 'Heads-ups and the evening note are both turned off.';
    if (c && !c.headsUps) return "You'll get one note in the evening.";
    if (c && !c.checkout) return "You'll get a heads-up before each craving window.";
    return "You'll get a heads-up before each craving window and one note in the evening.";
  },

  describe(c: NotificationChoices, now: Date = new Date(), meals: boolean = false): string {
    let what: string;
    if (isPausedAt(c, now) && c.pausedUntil) {
      const until = new Date(c.pausedUntil);
      const sameDay =
        until.getFullYear() === now.getFullYear() &&
        until.getMonth() === now.getMonth() &&
        until.getDate() === now.getDate();
      what = `Paused until ${sameDay ? '' : 'tomorrow at '}${TimeText.clock(until)}.`;
    } else if (!c.headsUps && !c.checkout) {
      what = 'Both are off.';
    } else {
      what = 'These are the same on every device where notifications are on.';
    }
    return meals ? `${what} Your meal reminders keep their own times.` : what;
  },
};

export const WeeklyText = {
  cardTitle: 'Your week is ready',
  cardLine: 'A short look back, from your own answers.',
  open: 'See your week',
  openingTitle: 'Your week',
  openingLine: 'A short look back, from your own answers.',
  focusCaption: 'One thing for this week',
  try: "I'll try it",
  trying: "You're trying this. Your next story will say what changed.",
  stopTrying: 'Not this week',
  cloudSizes: 'The bigger the cloud, the more often it was there.',
  cardTrying(title: string): string {
    return `You're trying: ${title}.`;
  },
};

export const FullnessText = {
  question: 'How does your body feel right now?',
  scale: ['VeryHungry', 'Hungry', 'Neutral', 'ComfortablyFull', 'TooFull'] as readonly BodyFeeling[],

  lead(moment: MealMoment): string {
    return moment === 'EndOfDay'
      ? 'Last one for today. Any answer is fine.'
      : 'Go by feel. Any answer is fine.';
  },

  of(feeling: BodyFeeling): string {
    switch (feeling) {
      case 'VeryHungry':
        return 'Very hungry';
      case 'Hungry':
        return 'A little hungry';
      case 'Neutral':
        return 'Neutral';
      case 'ComfortablyFull':
        return 'Comfortably full';
      case 'TooFull':
        return 'Too full';
      case 'NotSure':
        return 'Not sure';
      default:
        return 'Skip';
    }
  },

  reply(feeling: BodyFeeling, quiet: string | null = null): string | null {
    switch (feeling) {
      case 'VeryHungry':
      case 'Hungry':
        return Notes.enjoy;
      case 'TooFull':
        return "That happens, and it passes. There's nothing to make up for.";
      case 'Passed':
        return null;
      case 'ComfortablyFull':
        return 'Noticed. Thanks.';
      default:
        if (quiet !== null) return quiet;
        if (feeling === 'NotSure') {
          return "Not sure is fine. If it's been a while since you ate, eating is a good answer.";
        }
        return 'Noticed. Thanks.';
    }
  },
};

export const CheckoutText = {
  question: 'When did cravings show up today?',
  lead: 'A broad look back. Tap any that fit.',
  none: 'Hardly any',
  done: 'Done',
  skip: 'Not tonight',
  pushTitle: 'How was today?',
  pushBody: 'When cravings showed up, and how your body feels now. A few taps, or skip it.',

  of(part: DayPart): string {
    switch (part) {
      case 'Morning':
        return 'Morning';
      case 'Afternoon':
        return 'Afternoon';
      case 'Evening':
        return 'Evening';
      case 'LateEvening':
        return 'Late evening';
      default:
        return 'After midnight';
    }
  },
};

const SCALE_WORDS = [
  'Pick a number',
  'Barely there',
  'Barely there',
  'Just noticeable',
  'Just noticeable',
  'A steady pull',
  'A steady pull',
  'Strong',
  'Strong',
  'Hard to ignore',
  'Hard to ignore',
] as const;

export const CheckInScale = {
  showNumbers: false,

  word(level: number): string {
    const idx = Math.max(0, Math.min(10, Math.round(level)));
    return SCALE_WORDS[idx];
  },

  level(level: number): RiskLevel {
    return level >= 7 ? 'Danger' : level >= 4 ? 'Watch' : 'Calm';
  },
};
