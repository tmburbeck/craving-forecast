<script lang="ts">
  import {
    STORY_GROUND,
    STORY_HEIGHT,
    STORY_HILL_TOP,
    STORY_LABEL_TOP,
    STORY_WIDTH,
    type StoryArt,
  } from '../lib/presentation';
  import { appState } from '../lib/state.svelte';
  import type { StoryPaint } from '../lib/types';
  import PlantArt from './PlantArt.svelte';
  import { STORY_GARDEN_LOW } from './StoryGarden.svelte';

  interface Props {
    art: StoryArt;
  }

  let { art }: Props = $props();

  function color(paint: StoryPaint): string {
    switch (paint) {
      case 'FarHill':
        return 'var(--far-hill)';
      case 'Hill':
        return 'url(#story-hill)';
      case 'Soil':
        return 'var(--soil)';
      case 'Sun':
        return 'var(--sun)';
      case 'Meadow':
        return 'var(--edge)';
      default:
        return 'var(--contour)';
    }
  }

  function n(val: number): string {
    const r = Math.round(val * 100) / 100;
    return Object.is(r, -0) ? '0' : String(r);
  }
</script>

<!-- Draws the picture behind a slide of the weekly story (see StoryArt). The words on the slide say the same thing.
     In the garden StoryGarden's painting takes its place, all but the names under the hills and the path. -->
<svg class="story-art" viewBox="0 0 {STORY_WIDTH} {STORY_HEIGHT}" aria-hidden="true">
  <defs>
    <linearGradient id="story-hill" gradientUnits="userSpaceOnUse" x1="0" x2="0" y1={STORY_HILL_TOP} y2={STORY_GROUND}>
      <stop offset="0" style="stop-color:var(--hill-high)" />
      <stop offset="1" style="stop-color:var(--hill-low)" />
    </linearGradient>
    <linearGradient id="story-way" x1="0" x2="0" y1="0" y2="1">
      <stop offset=".6" style="stop-color:var(--rail-high)" />
      <stop offset=".97" style="stop-color:var(--rail-high);stop-opacity:0" />
    </linearGradient>
  </defs>
  <g class={appState.look === 'Ocean' ? undefined : 'drawn'}>
    {#each art.shapes as s}
      <path
        d={s.path}
        opacity={n(s.opacity)}
        style={s.line > 0
          ? `fill:none;stroke:${color(s.paint)};stroke-width:${n(s.line)};stroke-linecap:round`
          : `fill:${color(s.paint)}`}
      />
    {/each}
    {#each art.plants as p}
      <g transform="translate({n(p.x)} {n(p.y)}) scale({n(p.size)})">
        <PlantArt plant={p.plant} />
      </g>
    {/each}
  </g>
  {#if appState.look !== 'Ocean' && art.way !== null}
    <path
      class="way"
      d={art.way}
      transform="translate(0 {n(STORY_GROUND * (1 - STORY_GARDEN_LOW))}) scale(1 {n(STORY_GARDEN_LOW)})"
    />
  {/if}
  {#each art.labels as label}
    <text x={n(label.x)} y={n(STORY_LABEL_TOP + 15)}>{label.text}</text>
  {/each}
</svg>
