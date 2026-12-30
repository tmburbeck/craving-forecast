<script lang="ts">
  import { SignedOutError } from '../lib/api';
  import { LoopText } from '../lib/presentation';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';

  let busy = $state(false);
  let confirming = $state(false);
  let error = $state(false);

  const asks = $derived(appState.asks);

  async function set(keep: boolean) {
    if (busy) return;
    busy = true;
    error = false;
    try {
      await appState.keepAnswers(keep);
      confirming = false;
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

<!-- Where someone changes their mind about what Salus remembers. -->
{#if asks}
  <section class="stack" style="--gap:10px" aria-labelledby="kept-title">
    <h2 class="caps" id="kept-title">Your check-in answers</h2>
    <div class="card compact stack" style="--gap:10px">
      {#if asks.again}
        <p>{LoopText.keptBefore}</p>
        <div class="wrap">
          <button type="button" class="pill" disabled={busy} onclick={() => set(true)}
            >Remember all of it</button
          >
          <button type="button" class="pill" disabled={busy} onclick={() => set(false)}
            >Stop and erase</button
          >
        </div>
      {:else if asks.keepAnswers === true}
        <p>{LoopText.keptOn}</p>
        {#if confirming}
          <p style="font-weight:600">
            Erase them for good? Your craving check-ins and forecast stay.
          </p>
          <div class="wrap">
            <button type="button" class="pill" disabled={busy} onclick={() => set(false)}
              >Stop and erase</button
            >
            <button type="button" class="pill" disabled={busy} onclick={() => (confirming = false)}
              >Keep them</button
            >
          </div>
        {:else}
          <div class="wrap">
            <button type="button" class="pill" onclick={() => (confirming = true)}
              >Stop remembering</button
            >
          </div>
        {/if}
      {:else}
        <p>{LoopText.keptOff}</p>
        <div class="wrap">
          <button type="button" class="pill" disabled={busy} onclick={() => set(true)}
            >Start remembering</button
          >
        </div>
      {/if}
      {#if error}
        <p class="error" role="alert">
          That didn't go through. Check your connection and try again.
        </p>
      {/if}
    </div>
  </section>
{/if}
