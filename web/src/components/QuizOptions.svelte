<!-- The answers to one quiz question, used by the quiz and by the page for changing an answer later. -->
<script lang="ts">
  import { Icon } from './shared';
  import { OnboardingQuiz, type QuizAnswerValue, type QuizOption, type QuizQuestion } from '../lib/presentation';
  import type { Trigger } from '../lib/types';

  interface Props {
    question: QuizQuestion;
    answers: Record<string, unknown>;
    triggers: Set<Trigger>;
    disabled?: boolean;
    onPick: (opt: QuizOption) => void;
  }

  let { question, answers, triggers, disabled = false, onPick }: Props = $props();

  let open = $state(false);

  function isPicked(o: QuizOption): boolean {
    if (question.multi) {
      return triggers.has(o.value as Trigger);
    }
    return Object.prototype.hasOwnProperty.call(answers, question.key) && answers[question.key] === o.value;
  }

  function pressed(o: QuizOption): 'true' | 'false' {
    return isPicked(o) ? 'true' : 'false';
  }

  const others = $derived(
    question.others ? OnboardingQuiz.othersFor(question, answers as Record<string, QuizAnswerValue>) : null
  );
  const pickedOther = $derived(others ? others.some(isPicked) : false);
  const expanded = $derived(open || pickedOther);
</script>

<div class="stack" style="--gap:10px" role="group" aria-label={question.text}>
  {#each question.options as o (o.value)}
    <button
      type="button"
      class="option"
      aria-pressed={pressed(o)}
      onclick={() => onPick(o)}
      {disabled}
    >
      <span>{o.label}</span><span class="dot"></span>
    </button>
  {/each}
  {#if others !== null}
    <button
      type="button"
      class="option"
      aria-expanded={expanded ? 'true' : 'false'}
      onclick={() => (open = !open)}
      {disabled}
    >
      <span>{OnboardingQuiz.another}</span><span class="chev" aria-hidden="true"
        ><Icon name="back" size={16} stroke="2.2" /></span
      >
    </button>
    {#if expanded}
      <div class="other-hours">
        {#each others as o (o.value)}
          <button
            type="button"
            class="pill"
            aria-pressed={pressed(o)}
            onclick={() => onPick(o)}
            {disabled}>{o.label}</button
          >
        {/each}
      </div>
    {/if}
  {/if}
</div>
