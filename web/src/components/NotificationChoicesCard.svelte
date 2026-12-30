<script lang="ts">
  import { SignedOutError } from '../lib/api';
  import { ChoicesText, isPausedAt, Replies } from '../lib/presentation';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import type { NotificationsRequest } from '../lib/types';

  let busy = $state(false);
  let error = $state(false);
  // draws the boxes again after a failure, so a tick that wasn't saved doesn't stay
  let failed = $state(0);

  const choices = $derived(appState.asks?.notifications ?? null);
  const paused = $derived(choices ? isPausedAt(choices, new Date()) : false);
  const hasMeals = $derived((appState.asks?.glp?.mealHours?.length ?? 0) > 0);

  async function choose(change: NotificationsRequest) {
    if (busy) return;
    busy = true;
    error = false;
    try {
      await appState.chooseNotifications(change);
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
      } else {
        error = true;
        failed++;
      }
    } finally {
      busy = false;
    }
  }
</script>

<!-- Which notifications come, and a day off from them. The same on every device, unlike the on and off switch above it. -->
{#if choices}
  <section class="stack" style="--gap:10px" aria-labelledby="choices-title">
    <h2 class="caps" id="choices-title">{ChoicesText.title}</h2>
    <div class="card compact stack" style="--gap:10px">
      <p role="status">{ChoicesText.describe(choices, new Date(), hasMeals)}</p>
      {#key `h${failed}`}
        <label class="check">
          <input
            type="checkbox"
            checked={choices.headsUps}
            disabled={busy}
            onchange={() => choose({ headsUps: !choices.headsUps })}
          />
          {ChoicesText.headsUps}
        </label>
      {/key}
      {#key `c${failed}`}
        <label class="check">
          <input
            type="checkbox"
            checked={choices.checkout}
            disabled={busy}
            onchange={() => choose({ checkout: !choices.checkout })}
          />
          {ChoicesText.checkout}
        </label>
      {/key}
      {#if paused || choices.headsUps || choices.checkout}
        <div class="wrap">
          <button
            type="button"
            class="pill"
            disabled={busy}
            onclick={() => choose({ paused: !paused })}
          >
            {paused ? ChoicesText.resume : ChoicesText.pause}
          </button>
        </div>
      {/if}
      {#if error}
        <p class="error" role="alert">{Replies.failed}</p>
      {/if}
    </div>
  </section>
{/if}
