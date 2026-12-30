<script lang="ts">
  import { Noticing, PatternLand } from '../lib/presentation';
  import type { ForecastDto } from '../lib/types';

  interface Props {
    forecast: ForecastDto;
  }

  let { forecast }: Props = $props();

  const ROWS = [0, 1, 2, 3, 4, 5, 6] as const;

  const curve = $derived(Noticing.hills(forecast));
  const ridge = $derived(PatternLand.ridge(curve));

  const n = (v: number) => Number(v.toFixed(2)).toString();
  const place = (hour: number) => `${n(curve.along(hour) * 100)}%`;
</script>

<!-- The hills on Insights (see PatternLand). The sentence above says the same thing in words. -->
<div class="pattern-hills" aria-hidden="true">
  <svg viewBox="0 0 1000 200" preserveAspectRatio="none">
    <defs>
      <linearGradient id="pattern-hill" gradientUnits="userSpaceOnUse" x1="0" x2="0" y1="20" y2="180">
        <stop offset="0" style="stop-color:var(--hill-high)" />
        <stop offset="1" style="stop-color:var(--hill-low)" />
      </linearGradient>
    </defs>
    <path d={PatternLand.closed(PatternLand.backHill)} style="fill:var(--night-leaf-raised)" />
    <path d={PatternLand.closed(ridge)} fill="url(#pattern-hill)" />
    {#each ROWS as i}
      <path
        class="line"
        d={ridge}
        transform="translate(0 {9 + i * 14})"
        opacity={n(0.5 - i * 0.06)}
      />
    {/each}
  </svg>
  <div>
    {#each PatternLand.times as item}
      <span style="left:{place(item.hour)}">{item.name}</span>
    {/each}
  </div>
</div>
