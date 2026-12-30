<script lang="ts">
  import { Notes } from '../lib/presentation';
  import { router } from '../lib/router.svelte';

  const unsure = $derived(router.currentPath === '/checkin/unsure');
</script>

<div class="step olive table">
  <div class="table-view" aria-hidden="true">
    <img src="art/table.webp" alt="" width="1024" height="1536" /><i></i><i></i><i></i>
  </div>
  <div class="step-body">
    {#if unsure}
      <h1 class="heading">Not sure is fine.</h1>
      <p class="lead">If it's been a while since you ate, eating is a good answer.</p>
    {:else}
      <h1 class="heading">{Notes.enjoy}</h1>
      <p class="lead">{Notes.whatever}</p>
    {/if}
    <div class="step-end">
      <a class="btn btn-primary light" href="today">I'll go eat</a>
      {#if unsure}
        <a class="btn btn-primary deep" href="checkin/pull">I ate recently, keep going</a>
      {/if}
    </div>
  </div>
</div>
