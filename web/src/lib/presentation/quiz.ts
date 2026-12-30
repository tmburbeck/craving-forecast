import type {
  CravingType,
  GrazeDriver,
  MealTime,
  NudgeStyle,
  OnboardingRequest,
  SkippedMeal,
  Trigger,
  WorkSchedule,
} from '../types';
import { ALL_TRIGGERS } from '../types';
import { TimeText, TriggerLabels } from './wording';

export type QuizAnswerValue =
  | number
  | WorkSchedule
  | MealTime
  | GrazeDriver
  | SkippedMeal
  | Trigger
  | CravingType
  | NudgeStyle;

export interface QuizOption {
  value: QuizAnswerValue;
  label: string;
}

export interface QuizQuestion {
  key: string;
  text: string;
  options: readonly QuizOption[];
  multi?: boolean;
  others?: readonly QuizOption[];
}

function hours(from: number, to: number): QuizOption[] {
  const out: QuizOption[] = [];
  for (let h = from; h <= to; h++) {
    out.push({
      value: h % 24,
      label: TimeText.hour(h).replaceAll('\u00A0', ' '),
    });
  }
  return out;
}

const QUESTIONS: readonly QuizQuestion[] = [
  {
    key: 'wake',
    text: 'When do you usually wake up?',
    options: [
      { value: 5, label: '5 AM' },
      { value: 6, label: '6 AM' },
      { value: 7, label: '7 AM' },
      { value: 8, label: '8 AM' },
      { value: 9, label: '9 AM' },
    ],
    others: hours(10, 28),
  },
  {
    key: 'bed',
    text: 'When do you usually go to bed?',
    options: [
      { value: 21, label: '9 PM' },
      { value: 22, label: '10 PM' },
      { value: 23, label: '11 PM' },
      { value: 0, label: 'Midnight' },
      { value: 1, label: '1 AM' },
    ],
    others: hours(2, 20),
  },
  {
    key: 'sched',
    text: 'What is your typical work schedule?',
    options: [
      { value: 'Office', label: '9–5, on-site' },
      { value: 'Early', label: 'Early shift, done by 3' },
      { value: 'Evening', label: 'Evening shift' },
      { value: 'Night', label: 'Night shift, done in the morning' },
      { value: 'Remote', label: 'Remote or flexible' },
      { value: 'Rotating', label: 'Rotating or irregular' },
    ],
  },
  {
    key: 'meal',
    text: 'When do you usually eat your largest meal?',
    options: [
      { value: 'Breakfast', label: 'Breakfast' },
      { value: 'Lunch', label: 'Lunch' },
      { value: 'Dinner', label: 'Dinner' },
      { value: 'Late', label: 'Late at night' },
    ],
  },
  {
    key: 'graze',
    text: 'Do you tend to graze? What drives it?',
    options: [
      { value: 'Boredom', label: 'Boredom' },
      { value: 'Stress', label: 'Stress' },
      { value: 'Fatigue', label: 'Late-night fatigue' },
      { value: 'None', label: "I don't really graze" },
    ],
  },
  {
    key: 'skip',
    text: 'Which meal do you skip most often?',
    options: [
      { value: 'Breakfast', label: 'Breakfast' },
      { value: 'Lunch', label: 'Lunch' },
      { value: 'None', label: 'I rarely skip' },
    ],
  },
  {
    key: 'triggers',
    text: 'When do cravings usually get you?',
    options: ALL_TRIGGERS.map((t) => ({ value: t, label: TriggerLabels.of(t) })),
    multi: true,
  },
  {
    key: 'type',
    text: 'What do you usually reach for?',
    options: [
      { value: 'Sweet', label: 'Sweet' },
      { value: 'Salty', label: 'Salty or crunchy' },
      { value: 'Both', label: 'Anything, honestly' },
    ],
  },
  {
    key: 'style',
    text: 'What helps you more in the moment?',
    options: [
      { value: 'Snack', label: 'A snack ready to go' },
      { value: 'Distract', label: 'Something else to do' },
      { value: 'Mix', label: 'A mix of both' },
    ],
  },
];

export const OnboardingQuiz = {
  questions: QUESTIONS,
  another: 'Another time',
  hours,

  /** The answers to choose from under "Another time". Nobody goes to bed at the hour they get up. */
  othersFor(q: QuizQuestion, answers: Record<string, QuizAnswerValue>): QuizOption[] {
    const list = q.others ?? [];
    if (q.key !== 'bed' || answers.wake === undefined) return [...list];
    return list.filter((o) => o.value !== answers.wake);
  },

  /** Saved answers in quiz map form so they can be edited one at a time. */
  read(saved: OnboardingRequest): { answers: Record<string, QuizAnswerValue>; triggers: Set<Trigger> } {
    return {
      answers: {
        wake: saved.wakeHour,
        bed: saved.bedHour,
        sched: saved.schedule,
        meal: saved.largestMeal,
        graze: saved.graze,
        skip: saved.skip,
        type: saved.cravingType,
        style: saved.nudgeStyle,
      },
      triggers: new Set(saved.triggers ?? []),
    };
  },

  /** What someone answered, in the quiz's own words. */
  say(q: QuizQuestion, answers: Record<string, QuizAnswerValue>, triggers: ReadonlySet<Trigger>): string {
    if (q.multi) {
      return q.options
        .filter((o) => triggers.has(o.value as Trigger))
        .map((o) => o.label)
        .join(', ');
    }
    const all = [...q.options, ...(q.others ?? [])];
    return all.find((o) => o.value === answers[q.key])?.label ?? '';
  },

  buildRequest(
    answers: Record<string, QuizAnswerValue>,
    triggers: Iterable<Trigger>,
    timeZoneId: string
  ): OnboardingRequest {
    return {
      wakeHour: answers.wake as number,
      bedHour: answers.bed as number,
      schedule: answers.sched as WorkSchedule,
      largestMeal: answers.meal as MealTime,
      graze: answers.graze as GrazeDriver,
      skip: answers.skip as SkippedMeal,
      triggers: [...triggers],
      cravingType: answers.type as CravingType,
      nudgeStyle: answers.style as NudgeStyle,
      timeZoneId,
    };
  },
};
