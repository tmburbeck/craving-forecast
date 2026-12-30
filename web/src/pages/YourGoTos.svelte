<script lang="ts">
  import { onMount } from 'svelte';
  import { api, SignedOutError } from '../lib/api';
  import { GoToText, Notes, Replies } from '../lib/presentation';
  import { navigate, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import GoToList from '../components/GoToList.svelte';

  setTitle(`${GoToText.title} · Salus`);

  let foods = $state<string[]>([]);
  let activities = $state<string[]>([]);
  let loaded = $state(false);
  let busy = $state(false);
  let error = $state(false);

  async function run(action: () => Promise<void>): Promise<boolean> {
    if (busy) return false;
    busy = true;
    error = false;
    try {
      await action();
      return true;
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
      } else {
        error = true;
      }
      return false;
    } finally {
      busy = false;
    }
  }

  function load() {
    return run(async () => {
      const me = await api.getAboutMe();
      foods = [...me.foods];
      activities = [...me.activities];
      loaded = true;
    });
  }

  function save(nextFoods: string[], nextActivities: string[]) {
    return run(async () => {
      await appState.saveGoTos(nextFoods, nextActivities);
      foods = [...nextFoods];
      activities = [...nextActivities];
    });
  }

  onMount(() => {
    void load();
  });
</script>

<div class="wide close stack" style="--gap:20px">
  <div class="stack" style="--gap:8px">
    <h1 class="heading">{GoToText.title}</h1>
    <p class="body">{GoToText.lead}</p>
  </div>
  {#if loaded}
    <GoToList
      title={GoToText.foods}
      example={GoToText.foodsExample}
      items={foods}
      disabled={busy}
      onChange={(items) => save(items, activities)}
    />
    <GoToList
      title={GoToText.activities}
      example={GoToText.activitiesExample}
      items={activities}
      disabled={busy}
      onChange={(items) => save(foods, items)}
    />
    <p class="small muted center">{GoToText.privacy}</p>
  {:else if !error}
    <p class="body" role="status">Getting your list…</p>
  {/if}
  {#if error}
    <p class="error" role="alert">{Replies.failed}</p>
    {#if !loaded}
      <button type="button" class="btn btn-primary" onclick={load}>Try again</button>
    {/if}
  {/if}
  <p style="font-weight:600">{Notes.hunger}</p>
  <a class="btn btn-plain" style="align-self:center" href="/insights">Back to Insights</a>
</div>
