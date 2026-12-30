<script lang="ts">
  import { onMount, tick } from 'svelte';
  import { SignedOutError } from '../lib/api';
  import { Clock, LoopText, Notes } from '../lib/presentation';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import type { PhysicalHunger } from '../lib/types';
  import { lightClass } from '../components/Landscape.svelte';
  import { Choices, Icon } from '../components/shared';

  const ANSWERS = ['Yes', 'No', 'Not sure'] as const; // in the order of PhysicalHunger
  const HUNGER_ORDER: readonly PhysicalHunger[] = ['Yes', 'No', 'NotSure'];

  let questionEl = $state<HTMLHeadingElement | undefined>();
  let busy = $state(false);
  let error = $state(false);
  let later = $state(false);

  const asking = $derived(appState.asks !== null && appState.asks.keepAnswers === null && !later);
  // The question about keeping answers has more to read, so it stays on plain paper.
  const painted = $derived(!asking && appState.look === 'Garden');

  onMount(() => {
    appState.waveLevel = null;
    appState.helpedBefore = null;
  });

  async function decide(keep: boolean) {
    if (busy) return;
    busy = true;
    try {
      await appState.keepAnswers(keep);
      await tick();
      questionEl?.focus(); // the question changes in place, so move focus to it, as a new page would
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
      } else {
        error = true;
      }
    } finally {
      busy = false;
    }
  }

  async function checkInAnyway() {
    later = true;
    await tick();
    questionEl?.focus();
  }

  function next(index: number) {
    const answer = HUNGER_ORDER[index];
    appState.noteHunger(answer);
    navigate(answer === 'Yes' ? '/checkin/eat' : answer === 'No' ? '/checkin/pull' : '/checkin/unsure');
  }
</script>

<!-- Hunger comes first. "Yes" leads to eating and nowhere else. The answer is kept only by someone who has said yes to that. -->
<div class="step {painted ? `scenic ${lightClass(Clock.hour)}` : ''}">
  {#if painted}
    <salus-scene hour={Clock.text} along={Clock.along} blur="1.6" zoom="1.14" aria-hidden="true"></salus-scene>
  {/if}
  <div class="step-body">
    <a class="btn icon-btn" href="today" aria-label="Close"><Icon name="close" size={20} stroke="2.2" /></a>
    {#if asking}
      <h1 class="heading">{LoopText.askTitle}</h1>
      <p class="lead">{LoopText.askBody}</p>
      {#if appState.asks?.again}
        <p class="body">{LoopText.askAgain}</p>
      {/if}
      <p class="body">{LoopText.askSmall} <a href="privacy">Privacy policy</a></p>
      <p style="font-weight:600">{Notes.hunger}</p>
      <div class="step-end">
        {#if error}
          <p class="error" role="alert">
            Couldn't save that. You can still check in, and Salus will ask another time.
          </p>
          <button type="button" class="btn btn-primary" onclick={checkInAnyway}>Check in anyway</button>
        {:else}
          <button type="button" class="btn btn-primary" disabled={busy} onclick={() => decide(true)}
            >Yes, remember them</button
          >
          <button type="button" class="btn btn-primary" disabled={busy} onclick={() => decide(false)}
            >No, don't keep them</button
          >
        {/if}
      </div>
    {:else}
      <h1 class="heading" tabindex="-1" bind:this={questionEl}>Are you physically hungry?</h1>
      <p class="body">A growling stomach, low energy, or a while since you ate.</p>
      <Choices leaves={true} label="Are you physically hungry?" options={ANSWERS} onPick={next} />
      <a class="btn btn-plain muted small support" href="support">Find support</a>
    {/if}
  </div>
</div>
