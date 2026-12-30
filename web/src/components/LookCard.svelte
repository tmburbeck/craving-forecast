<script lang="ts">
  import { SignedOutError } from '../lib/api';
  import { DayLandscape, LookText, Replies } from '../lib/presentation';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import { ALL_LOOKS, type SalusLook } from '../lib/types';
  import Landscape from './Landscape.svelte';

  let busy = $state(false);
  let error = $state(false);

  const worn = $derived(appState.asks?.look ?? null);

  async function pick(look: SalusLook) {
    if (busy || look === appState.look) return;
    busy = true;
    error = false;
    try {
      await appState.pickLook(look);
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

<!-- Which look Salus wears, for people with Premium. Everyone else has the garden and isn't told otherwise here. -->
{#if worn}
  <div class="card compact stack" style="--gap:12px">
    <p><b style="font-weight:600">{LookText.title}.</b> {LookText.lead}</p>
    <div class="looks" role="group" aria-label={LookText.title}>
      {#each ALL_LOOKS as look}
        <button
          type="button"
          class="look"
          aria-pressed={look === worn ? 'true' : 'false'}
          disabled={busy}
          onclick={() => pick(look)}
        >
          <span class="look-view light-day" data-look={look.toLowerCase()}>
            <Landscape forecast={DayLandscape.example} hour={13.5} as={look} />
          </span>
          <span>{LookText.of(look)}</span>
        </button>
      {/each}
    </div>
    {#if error}
      <p class="error" role="alert">{Replies.failed}</p>
    {/if}
  </div>
{/if}
