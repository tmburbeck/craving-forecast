<script lang="ts">
  import type { Snippet } from 'svelte';

  interface Props {
    /** Only a card or two per screen gets a vine, so the screen feels alive but never busy. */
    vine?: boolean;
    children: Snippet;
  }

  let { vine = false, children }: Props = $props();
</script>

<div class="grow-in">
  {#if vine}
    <leaf-border aria-hidden="true"></leaf-border>
  {/if}
  {@render children()}
</div>
