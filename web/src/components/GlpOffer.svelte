<script lang="ts">
  import { onMount } from 'svelte';
  import { GlpText } from '../lib/presentation';
  import { appState } from '../lib/state.svelte';
  import { Fold } from './shared';

  const DISMISS_KEY = 'salus.glpPromptDismissed';
  let show = $state(false);

  onMount(() => {
    try {
      show = localStorage.getItem(DISMISS_KEY) === null;
    } catch {
      // storage blocked
    }
  });

  function dismiss() {
    show = false;
    try {
      localStorage.setItem(DISMISS_KEY, '1');
    } catch {
      // storage blocked
    }
  }
</script>

<!-- Offered once on Today. "No thanks" stays on this device, so Salus's server never learns who said it. -->
{#if show && appState.asks !== null && !appState.asks.glp}
  <Fold title={GlpText.offerTitle}>
    <p class="body">{GlpText.offerBody}</p>
    <div class="wrap">
      <a class="btn pill" href="/glp-1">See how</a>
      <button type="button" class="btn btn-plain muted" onclick={dismiss}>No thanks</button>
    </div>
  </Fold>
{/if}
