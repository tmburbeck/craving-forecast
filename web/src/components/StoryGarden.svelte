<script module lang="ts">
  /** Painted hills look right a little lower than drawn ones. StoryPicture lowers the path to match. */
  export const STORY_GARDEN_LOW = 0.8;
</script>

<script lang="ts">
  import { STORY_GROUND, STORY_HEIGHT, type StoryArt } from '../lib/presentation';
  import { appState } from '../lib/state.svelte';

  interface Props {
    art: StoryArt;
  }

  let { art }: Props = $props();

  let lastSun = $state('200 200');

  function up(y: number): number {
    return STORY_HEIGHT - STORY_GROUND + (STORY_GROUND - y) * STORY_GARDEN_LOW;
  }

  function n(val: number): string {
    const r = Math.round(val * 100) / 100;
    return Object.is(r, -0) ? '0' : String(r);
  }

  const sun = $derived(art.light ? `${n(art.light.x)} ${n(up(art.light.y))}` : lastSun);
  const ridge = $derived(art.ridge.map((y) => n(up(y))).join(' '));

  $effect(() => {
    if (art.light) {
      lastSun = `${n(art.light.x)} ${n(up(art.light.y))}`;
    }
  });
</script>

<!-- The painted garden behind the weekly story. It stays as the slides change, so its hills rise and sink from one slide to the next.
     StoryPicture draws the same picture for the ocean look, and for a browser that can't paint. -->
{#if appState.look !== 'Ocean'}
  <salus-scene
    hour={n(art.hour)}
    {ridge}
    far={n(up(art.farTop))}
    {sun}
    sunless={art.light === null ? '' : undefined}
    plants={art.plants.length > 0 ? '' : undefined}
    blur="1.2"
    zoom="2"
    aria-hidden="true"
  ></salus-scene>
{/if}
