<script lang="ts">
  import { setTitle } from '../lib/router.svelte';
  import { Brand } from '../components/shared';

  setTitle('Not found · Salus');
</script>

<div class="narrow stack" style="--gap:16px;justify-content:center">
  <Brand />
  <h1 class="heading">This page doesn't exist</h1>
  <a class="btn btn-primary" href="/">Go to Salus</a>
</div>
