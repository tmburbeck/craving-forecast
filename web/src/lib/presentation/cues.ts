import type { Cue, FollowUpAnswer, LoopChoice, Mood, Trigger } from '../types';

export const Cues = {
  outside: ['SeeingFood', 'Tv', 'Social', 'ClockTime'] as readonly Cue[],
  body: ['Growling', 'LowEnergy', 'LongGap', 'PoorSleep', 'UpLate'] as readonly Cue[],

  /** A growling stomach is a hunger answer, so it's kept only with permission, like the others. */
  needsPermission(cue: Cue): boolean {
    return cue === 'Growling';
  },

  /** Irritable and restless can be feelings or hunger, so Salus asks when the person last ate. */
  unclear(mood: Mood | null | undefined): boolean {
    return mood === 'Irritable' || mood === 'Restless';
  },

  /** These sound like hunger, whatever was answered before. */
  soundsLikeHunger(cues: Iterable<Cue>): boolean {
    for (const c of cues) {
      if (c === 'Growling' || c === 'LongGap') return true;
    }
    return false;
  },

  /**
   * The situations the forecast already learns from. Cues and feelings with no match there are recorded only.
   * Stressed and bored have always been among them.
   */
  context(cues: Iterable<Cue>, mood: Mood | null | undefined, hour: number): Trigger[] {
    const out: Trigger[] = [];
    const add = (t: Trigger | null) => {
      if (t && !out.includes(t)) out.push(t);
    };
    for (const c of cues) {
      switch (c) {
        case 'Tv':
          add('Tv');
          break;
        case 'Social':
          add('Social');
          break;
        case 'LongGap':
          add('Gap');
          break;
        case 'PoorSleep':
          add('Sleep');
          break;
        case 'UpLate':
          add('Late');
          break;
        case 'LowEnergy':
          if (hour >= 11 && hour < 18) add('Slump');
          break;
      }
    }
    if (mood === 'Stressed') add('Stress');
    else if (mood === 'Bored') add('Bored');
    return out;
  },
};

export const FollowUps = {
  answersFor(choice: LoopChoice): readonly FollowUpAnswer[] {
    return choice === 'Ate'
      ? (['Better', 'Same', 'NotAsGood', 'NotSure'] as const)
      : (['Stronger', 'Same', 'Weaker'] as const);
  },

  fits(choice: LoopChoice, answer: FollowUpAnswer): boolean {
    return answer === 'Passed' || FollowUps.answersFor(choice).includes(answer);
  },
};
