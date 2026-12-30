<script lang="ts">
  import { api } from '../lib/api';
  import { storyArtFor, WeeklyText } from '../lib/presentation';
  import { appState } from '../lib/state.svelte';
  import type { ForecastDto, StorySlide } from '../lib/types';
  import StoryPicture from './StoryPicture.svelte';

  const OPENING: StorySlide = { scene: 'Opening', title: '', lines: [] };

  let ready = $state(false);
  let trying = $state<string | null>(null);
  let loadedFor: ForecastDto | null = null;

  const art = $derived(storyArtFor(OPENING, appState.look));

  async function load(forecast: ForecastDto | null) {
    loadedFor = forecast;
    try {
      const story = await api.getWeek();
      ready = story.slides.length > 0;
      trying = story.trying ?? null;
    } catch {
      ready = false;
    }
  }

  // Loads on mount and reloads if a new day brings a new forecast (and possibly a new week).
  $effect(() => {
    const f = appState.forecast;
    if (f !== loadedFor || loadedFor === null) {
      void load(f);
    }
  });
</script>

<!-- The way in to the weekly story. It's an extra, so it stays off the page until there's a week to show, and when it can't be fetched. -->
{#if ready}
  <section class="card weekly light-dawn" aria-labelledby="weekly-title">
    <StoryPicture {art} />
    <div class="stack" style="--gap:6px">
      <h2 class="title" id="weekly-title">{WeeklyText.cardTitle}</h2>
      <p>{trying !== null ? WeeklyText.cardTrying(trying) : WeeklyText.cardLine}</p>
    </div>
    <a class="btn btn-primary" href="/week">{WeeklyText.open}</a>
  </section>
{/if}
