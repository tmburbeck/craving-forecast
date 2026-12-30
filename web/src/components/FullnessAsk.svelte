<script lang="ts">
  import { tick } from 'svelte';
  import { SignedOutError } from '../lib/api';
  import { FullnessText, Replies, TodayText } from '../lib/presentation';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import type { BodyFeeling, MealMoment } from '../lib/types';
  import { Fold } from './shared';

  interface Props {
    /** Set when Salus is asking. Null/undefined: nobody asked, so it waits to be opened. */
    moment?: MealMoment | null;
  }

  let { moment = null }: Props = $props();

  let saidEl = $state<HTMLParagraphElement | undefined>();
  let reply = $state<string | null>(null); // stays in place, since the top of the page may be out of sight
  let busy = $state(false);
  let error = $state(false);

  async function answer(feeling: BodyFeeling) {
    if (busy) return;
    busy = true;
    error = false;
    try {
      reply = await appState.fullness(moment ?? 'Anytime', feeling);
      if (moment == null) {
        await tick();
        saidEl?.focus(); // the button that was tapped is gone
      }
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
</script>

{#snippet answers(m: MealMoment)}
  <p class="body">{FullnessText.lead(m)}</p>
  <div class="scale" role="group" aria-label={FullnessText.question}>
    {#each FullnessText.scale as feeling}
      <button type="button" class="pill" disabled={busy} onclick={() => answer(feeling)}>
        {FullnessText.of(feeling)}
      </button>
    {/each}
  </div>
  <div class="wrap">
    <button type="button" class="pill" disabled={busy} onclick={() => answer('NotSure')}>
      {FullnessText.of('NotSure')}
    </button>
    {#if m !== 'Anytime'}
      <button
        type="button"
        class="btn btn-plain muted"
        disabled={busy}
        onclick={() => answer('Passed')}
      >
        {FullnessText.of('Passed')}
      </button>
    {/if}
  </div>
  {#if error}
    <p class="error" role="alert">{Replies.failed}</p>
  {/if}
{/snippet}

<!-- The hunger and fullness scale, in words along a stem. Salus asks at the end of the evening checkout (moment set);
     the rest of the time it waits in a line that someone can open. -->
{#if moment}
  <section class="card sage stack" style="--gap:12px" aria-labelledby="full-title">
    <h2 class="title" id="full-title">{FullnessText.question}</h2>
    {@render answers(moment)}
  </section>
{:else}
  <Fold title={TodayText.fullness}>
    <p role="status" class="fold-reply" tabindex="-1" bind:this={saidEl}>{reply ?? ''}</p>
    {#if reply === null}
      {@render answers('Anytime')}
    {:else}
      <div class="wrap">
        <button type="button" class="pill" onclick={() => (reply = null)}>Answer again</button>
      </div>
    {/if}
  </Fold>
{/if}
