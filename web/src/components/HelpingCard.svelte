<script lang="ts">
  import { HelpText } from '../lib/presentation';
  import { appState } from '../lib/state.svelte';

  const helping = $derived(appState.asks?.helping ?? null);
  const groups = $derived(
    helping
      ? ([
          [HelpText.cravings, helping.cravings],
          [HelpText.eating, helping.eating],
        ] as const).filter(([, items]) => items.length > 0)
      : []
  );
</script>

{#if helping}
  <section class="card sage stack" style="--gap:14px" aria-labelledby="helping-title">
    <h2 class="title" id="helping-title">{HelpText.title}</h2>
    {#each groups as [title, items]}
      <div class="stack" style="--gap:6px">
        <h3 style="font-weight:600;font-size:1rem">{title}</h3>
        <ul class="ideas body">
          {#each items as item}
            <li>{item}</li>
          {/each}
        </ul>
      </div>
    {/each}
    <p class="small">{HelpText.small}</p>
  </section>
{/if}
