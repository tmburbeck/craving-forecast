<script lang="ts">
  import { SignedOutError } from '../lib/api';
  import { CheckoutText, Replies } from '../lib/presentation';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import type { CheckoutDto, DayPart } from '../lib/types';

  interface Props {
    ask: CheckoutDto;
  }

  let { ask }: Props = $props();

  let came = $state<DayPart[]>([]);
  let busy = $state(false);
  let error = $state(false);

  function toggle(part: DayPart) {
    came = came.includes(part) ? came.filter((p) => p !== part) : [...came, part];
  }

  async function send(parts: DayPart[] | null) {
    if (busy) return;
    busy = true;
    error = false;
    try {
      await appState.checkout(ask, parts);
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

<!-- The first half of the evening checkout. Any number of times can be picked, and how the body feels comes after it. -->
<section class="card sage stack" style="--gap:12px" aria-labelledby="checkout-title">
  <div class="stack" style="--gap:4px">
    <h2 class="title" id="checkout-title">{CheckoutText.question}</h2>
    <p class="body">{CheckoutText.lead}</p>
  </div>
  <div class="wrap" role="group" aria-labelledby="checkout-title">
    {#each ask.parts as part}
      <button
        type="button"
        class="pill"
        aria-pressed={came.includes(part) ? 'true' : 'false'}
        disabled={busy}
        onclick={() => toggle(part)}
      >
        {CheckoutText.of(part)}
      </button>
    {/each}
  </div>
  <div class="wrap">
    {#if came.length > 0}
      <button
        type="button"
        class="btn btn-primary"
        style="width:auto;min-height:48px;font-size:16px"
        disabled={busy}
        onclick={() => send(came)}
      >
        {CheckoutText.done}
      </button>
    {:else}
      <button type="button" class="pill" disabled={busy} onclick={() => send(came)}>
        {CheckoutText.none}
      </button>
    {/if}
    <button type="button" class="btn btn-plain muted" disabled={busy} onclick={() => send(null)}>
      {CheckoutText.skip}
    </button>
  </div>
  {#if error}
    <p class="error" role="alert">{Replies.failed}</p>
  {/if}
</section>
