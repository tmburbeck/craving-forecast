import type { FollowUpAnswer, Help, LoopChoice } from '../types';

export const Helping = {
  most: 4,

  /** Whether a follow-up went well enough to ask what helped. Anything else is left alone. */
  asks(answer: FollowUpAnswer | null | undefined): boolean {
    return answer === 'Better' || answer === 'Weaker';
  },

  answersFor(choice: LoopChoice): readonly Help[] {
    return choice === 'Ate'
      ? (['WhatIWanted', 'NoRush', 'Company', 'InTime'] as const)
      : (['Time', 'Moving', 'Talking', 'Hobby', 'Rest', 'Eating'] as const);
  },
};
