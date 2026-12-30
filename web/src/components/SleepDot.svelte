<script lang="ts">
  import { SignedOutError } from '../lib/api';
  import { Replies, SleepText } from '../lib/presentation';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import type { SleepQuality } from '../lib/types';

  interface Props {
    sleep?: SleepQuality | null;
  }

  let { sleep = null }: Props = $props();

  let open = $state(false);
  let busy = $state(false);
  let error = $state(false);

  function look(q: SleepQuality): string {
    return q === 'Good' ? 'rested' : q === 'Ok' ? 'bit-short' : 'short';
  }

  async function change(answer: SleepQuality) {
    if (busy) return;
    if (answer === sleep) {
      open = false;
      return;
    }
    busy = true;
    error = false;
    try {
      await appState.setSleep(answer);
      open = false;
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

<!-- Sleep as a dot and a word. Tapping it says why, and lets someone change the answer. -->
{#if sleep}
  <!-- svelte-ignore a11y_no_static_element_interactions -->
  <div
    class="sleep-spot"
    onkeydown={(e) => {
      if (e.key === 'Escape') open = false;
    }}
  >
    <button
      type="button"
      class="sleep"
      aria-expanded={open ? 'true' : 'false'}
      onclick={() => (open = !open)}
    >
      <span class="sleep-dot {look(sleep)}" aria-hidden="true"></span> Sleep: {SleepText.of(sleep).toLowerCase()}
    </button>
    {#if open}
      <section class="card sleep-why stack" style="--gap:12px" aria-label="About your sleep">
        <p>{SleepText.why}</p>
        {#if sleep !== 'Good'}
          <p class="body">{SleepText.kind}</p>
        {/if}
        <div class="wrap" role="group" aria-label="Change your answer">
          {#each SleepText.answers as answer}
            <button
              type="button"
              class="pill"
              aria-pressed={answer === sleep ? 'true' : 'false'}
              disabled={busy}
              onclick={() => change(answer)}
            >
              <span class="sleep-dot {look(answer)}" aria-hidden="true"></span>{SleepText.of(answer)}
            </button>
          {/each}
        </div>
        {#if error}
          <p class="error" role="alert">{Replies.failed}</p>
        {/if}
        <a class="small" href={SleepText.sourceUrl} target="_blank" rel="noopener noreferrer"
          >Where this comes from</a
        >
      </section>
    {/if}
  </div>
{:else}
  <span class="sleep"><span class="sleep-dot" aria-hidden="true"></span> Sleep: {SleepText.noAnswer}</span>
{/if}
