<script lang="ts">
  import { SignedOutError } from '../lib/api';
  import { GlpText } from '../lib/presentation';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import { ALL_COMFORTS, type GlpDto } from '../lib/types';

  interface Props {
    glp: GlpDto;
    /** On the mode's own page the comfort question is always there, so there's nothing to skip. */
    always?: boolean;
  }

  let { glp, always = false }: Props = $props();

  let busy = $state(false);
  let error = $state(false);

  const given = $derived(appState.comfortGiven);

  async function run(action: () => Promise<void>) {
    if (busy) return;
    busy = true;
    error = false;
    try {
      await action();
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

<section class="card sage stack" style="--gap:12px" aria-labelledby="glp-ask">
  {#if given !== null}
    <div role="status" class="stack" style="--gap:8px">
      <h2 class="title" id="glp-ask">{GlpText.answer(given)}</h2>
      <p class="body">{GlpText.reply(given)}</p>
      {#if given !== 'Fine' && glp.worthACall}
        <p style="font-weight:600">{GlpText.worthACall}</p>
      {/if}
    </div>
    {#if given !== 'Fine'}
      <div class="wrap"><a class="btn pill" href="/glp-1#when-to-call">When to call someone</a></div>
    {/if}
  {:else if glp.askComfort || always}
    <h2 class="title" id="glp-ask">{GlpText.question}</h2>
    <div class="wrap">
      {#each ALL_COMFORTS as answer}
        <button
          type="button"
          class="pill"
          disabled={busy}
          onclick={() => run(() => appState.comfort(answer))}>{GlpText.answer(answer)}</button
        >
      {/each}
      {#if !always}
        <button
          type="button"
          class="btn btn-plain muted"
          disabled={busy}
          onclick={() => run(() => appState.comfort('Passed'))}>{GlpText.answer('Passed')}</button
        >
      {/if}
    </div>
  {:else}
    <h2 class="title" id="glp-ask">{GlpText.change}</h2>
    <div class="wrap">
      <button type="button" class="pill" disabled={busy} onclick={() => run(() => appState.glpSame())}
        >No, the same</button
      >
      <a class="btn pill" href="/glp-1">Yes, update it</a>
    </div>
  {/if}
  {#if error}
    <p class="error" role="alert">That didn't go through. Check your connection and try again.</p>
  {/if}
</section>
