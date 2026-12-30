<script lang="ts">
  import type { Plant } from '../lib/presentation';

  interface Props {
    plant: Plant;
    /** 0 is just sprouting, 1 is fully grown. */
    open?: number;
    /** Where its root goes, as left and top styles. */
    place?: string;
  }

  let { plant, open = 1, place = '' }: Props = $props();

  const n = (v: number) => Number(v.toFixed(3)).toString();
</script>

<!-- One plant, drawn by drawPlant and placed by whoever uses it. Its flower opens past the halfway point. -->
<svg
  class="plant {plant.roomy ? 'roomy' : ''}"
  style="{place};--green:var(--plant-{plant.shade})"
  aria-hidden="true"
>
  <g class="size">
    <g class="grow" style="transform:scale({n(0.3 + 0.7 * open)})">
      <g class="sprout" style="animation-delay:{n(plant.x * 0.9)}s,{n(1 + plant.x)}s">
        {#if plant.stem.length > 0}
          <path class="stem" d={plant.stem} />
        {/if}
        <path class="leaves" d={plant.leaves} />
        <path class="lit" d={plant.lit} />
        {#if plant.head.length > 0}
          <path class="head {open < 0.55 ? 'closed' : ''}" d={plant.head} />
          <circle class="heart {open < 0.55 ? 'closed' : ''}" cy={n(-plant.height)} r="4.5" />
        {/if}
      </g>
    </g>
  </g>
</svg>
