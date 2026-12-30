<script lang="ts">
  import type { Snippet } from 'svelte';

  interface Props {
    title: string;
    group?: string;
    children: Snippet;
  }

  let { title, group = 'explore', children }: Props = $props();
</script>

<details class="fold" name={group}>
  <summary>
    <h3>{title}</h3>
    <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">
      <path d="M6 9l6 6 6-6" />
    </svg>
  </summary>
  <div class="fold-body stack" style="--gap:12px">
    {@render children()}
  </div>
</details>
