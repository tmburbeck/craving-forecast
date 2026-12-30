<script module lang="ts">
  import { DayLandscape } from '../lib/presentation';

  let landscapeCount = 0;

  /** The color of the light at an hour, as a class from theme.css. */
  export function lightClass(hour: number): string {
    return `light-${DayLandscape.lightAt(hour).toLowerCase()}`;
  }
</script>

<script lang="ts">
  import { DayCurve, Shore, TimeText } from '../lib/presentation';
  import { appState } from '../lib/state.svelte';
  import type { ForecastDto, SalusLook } from '../lib/types';
  import PlantArt from './PlantArt.svelte';

  interface Props {
    forecast: ForecastDto;
    /** The hour being looked at, on a 24+ scale after midnight. */
    hour?: number;
    /** What the page says about that hour, for screen readers moving the slider. */
    words?: string;
    /** Leave this out for a picture nobody can move. */
    onLook?: (hour: number) => void;
    /** Draws this look whatever Salus is wearing, for choosing between them. */
    as?: SalusLook;
  }

  let { forecast, hour = 0, words = '', onLook, as: lookAs }: Props = $props();

  const me = ++landscapeCount; // two landscapes can be on the page at once, so their gradients need their own names
  const id = (name: string) => `${name}-${me}`;
  const n = (v: number) => Number(v.toFixed(3)).toString();
  const percent = (share: number) => `${n(share * 100)}%`;

  // The garden's line under the hills: the ridge, pressed flatter.
  const RAIL_HEIGHT = 56;
  const OCEAN_PLANTS = DayLandscape.plantsOf('Ocean');
  const STEM_PLANTS = DayLandscape.plants.filter((p) => p.stem.length > 0);
  const SEA_ROWS = [0, 1, 2, 3, 4] as const;

  const ocean = $derived((lookAs ?? appState.look) === 'Ocean');
  const land = $derived(new DayLandscape(forecast));

  function railY(h: number): number {
    return RAIL_HEIGHT - 6 - (188 - land.y(h)) * 0.4;
  }

  const rail = $derived.by(() => {
    const hours = land.curve.lastHour - DayCurve.firstHour;
    const pts: string[] = [];
    for (let i = 0; i <= 120; i++) {
      pts.push(`${n(i / 0.12)} ${n(railY(DayCurve.firstHour + (i / 120) * hours))}`);
    }
    return `M${pts.join('L')}`;
  });

  const water = $derived(Array.from({ length: 8 }, (_, i) => Shore.water(land, i)));

  function look(e: Event) {
    const parsed = Number((e.currentTarget as HTMLInputElement).value);
    if (!Number.isNaN(parsed)) {
      onLook?.(parsed);
    }
  }
</script>

<!-- The day as a landscape, with the sun on the hour being looked at.
     The garden is painted (js/painted.js), and the line under the hills rises where cravings tend to show up.
     Young plants grow as the day goes by. They follow the clock only, never what someone did, so nothing here is a reward and nothing wilts.
     With the ocean look the same line is the water: a boat sits on the hour, and the sun crosses the sky above it. -->
<div class="land {ocean ? '' : 'painted'}" aria-hidden={onLook ? undefined : 'true'}>
  {#if ocean}
    <span
      class="sun"
      style="--x:{percent(land.curve.along(hour))};--y:{percent((Shore.sunY(land.curve.along(hour)) + 16) / 300)}"
      aria-hidden="true"
    ></span>
    <svg class="gulls" viewBox="0 0 40 14" style="left:70%;top:21%" aria-hidden="true">
      <path d={Shore.gulls} />
    </svg>
    <svg
      class="headland"
      viewBox="0 0 120 70"
      style="left:13%;top:{percent(Shore.horizon / 300)}"
      aria-hidden="true"
    >
      <circle class="beam" cx="56" cy="11.5" r="17" />
      <path class="fill rock" d={Shore.headland} />
      <path class="tower" d={Shore.tower} />
      <path class="band" d={Shore.band} />
      <path class="lamp" d={Shore.lamp} />
      <path class="band" d={Shore.roof} />
    </svg>
    <svg class="layer" viewBox="0 0 1000 300" preserveAspectRatio="none" aria-hidden="true">
      <defs>
        <linearGradient id={id('sea')} gradientUnits="userSpaceOnUse" x1="0" x2="0" y1="128" y2="210">
          <stop offset="0" style="stop-color:var(--far-hill)" />
          <stop offset="1" style="stop-color:var(--hill-high)" />
        </linearGradient>
      </defs>
      <rect y={n(Shore.horizon)} width="1000" height="172" fill="url(#{id('sea')})" />
      {#each SEA_ROWS as i}
        <path
          class="line"
          d="M0 0H1000"
          transform="translate(0 {n(Shore.horizon + 5 + i * (6 + i))})"
          stroke-dasharray="{60 + i * 34} {26 + i * 8} {18 + i * 9} {40 + i * 6}"
          opacity={n(0.6 - i * 0.07)}
        />
      {/each}
    </svg>
    <svg
      class="glint"
      viewBox="-40 0 80 44"
      style="left:{percent(land.curve.along(hour))};top:{percent(Shore.horizon / 300)}"
      aria-hidden="true"
    >
      <path d="M-17 3H17M-22 9H9M13 9H24M-13 15H20M-26 22H-6M0 22H15M-10 29H10M-4 37H15" />
    </svg>
    <svg
      class="boat"
      viewBox="0 0 44 46"
      style="left:{percent(land.curve.along(hour))};top:{percent((Shore.y(land, hour) + 2) / 300)};--lean:{n(Shore.lean(land, hour))}deg"
      aria-hidden="true"
    >
      <path class="mast" d={Shore.mast} />
      <path class="sail" d={Shore.mainSail} />
      <path class="sail jib" d={Shore.jib} />
      <path class="hull" d={Shore.hull} />
    </svg>
    <svg class="layer" viewBox="0 0 1000 300" preserveAspectRatio="none" aria-hidden="true">
      <defs>
        <linearGradient id={id('swell')} gradientUnits="userSpaceOnUse" x1="0" x2="0" y1="95" y2="235">
          <stop offset="0" style="stop-color:var(--hill-high)" />
          <stop offset=".55" style="stop-color:var(--hill-low)" />
          <stop offset="1" style="stop-color:var(--hill-high)" />
        </linearGradient>
      </defs>
      <path d={DayLandscape.closed(water[0])} fill="url(#{id('swell')})" />
      {#each water.slice(1) as line, idx}
        <path class="line" d={line} opacity={n(0.62 - (idx + 1) * 0.05)} />
      {/each}
      <path class="crest" d={water[0]} />
    </svg>
    <svg class="layer shore" viewBox="0 0 1000 300" preserveAspectRatio="none" aria-hidden="true">
      <path d={DayLandscape.closed(Shore.foam)} style="fill:var(--foam)" opacity=".55" transform="translate(0 -7)" />
      <path class="fill" d={DayLandscape.closed(Shore.foam)} style="fill:var(--soil)" />
      <path d={Shore.foam} transform="translate(0 7)" fill="none" style="stroke:var(--soil-shade)" stroke-width="13" opacity=".13" />
      <path d={Shore.foam} fill="none" style="stroke:var(--foam)" stroke-width="5" stroke-linecap="round" />
      <path d={Shore.tide} transform="translate(0 7)" fill="none" style="stroke:var(--foam)" stroke-width="1.6" opacity=".6" />
      <path d={Shore.tide} transform="translate(0 30)" fill="none" style="stroke:var(--soil-line)" opacity=".5" />
    </svg>
    {#each OCEAN_PLANTS as p}
      <PlantArt
        plant={p}
        open={land.opened(hour, p.x)}
        place="left:{percent(p.x)};top:{percent((DayLandscape.ground(p.x) + 15) / 300)}"
      />
    {/each}
    {#each STEM_PLANTS as p, i}
      <svg
        class="root find {p.roomy ? 'roomy' : ''}"
        style="left:{percent(p.x + 0.022)};top:{percent((DayLandscape.ground(p.x) + 17 + (i % 2) * 5) / 300)}"
        aria-hidden="true"
      >
        <path d={Shore.finds[i % 3]} transform="rotate({((i * 47) % 60) - 30} 0 6) scale(.9)" />
      </svg>
    {/each}
  {:else}
    <salus-scene
      hour={n(hour)}
      along={n(land.curve.along(hour))}
      plants=""
      plain={onLook ? undefined : ''}
      aria-hidden="true"
    ></salus-scene>
  {/if}

  {#if onLook}
    {#if !ocean}
      <div class="rail" aria-hidden="true">
        <svg viewBox="0 0 1000 {RAIL_HEIGHT}" preserveAspectRatio="none">
          <defs>
            <linearGradient id={id('rail')} gradientUnits="userSpaceOnUse" x1="0" x2="0" y1="0" y2={RAIL_HEIGHT}>
              <stop offset="0" style="stop-color:var(--rail-high)" />
              <stop offset="1" style="stop-color:var(--on-dark)" stop-opacity=".55" />
            </linearGradient>
          </defs>
          <path d={rail} stroke="url(#{id('rail')})" />
        </svg>
        <span class="bead" style="left:{percent(land.curve.along(hour))};top:{n(railY(hour))}px"></span>
      </div>
    {/if}
    <day-drag>
      <input
        type="range"
        min={DayCurve.firstHour}
        max={n(land.curve.lastHour - 0.25)}
        step="0.25"
        value={n(land.curve.place(hour))}
        oninput={look}
        aria-label="Look through your day"
        aria-valuetext="{TimeText.around(Math.trunc(hour))}: {words}"
      />
    </day-drag>
    <div class="hours" aria-hidden="true">
      <span>Morning</span>
      <span style="--x:{percent(land.curve.along(12))}">Midday</span>
      <span style="--x:{percent(land.curve.along(18))}">Evening</span>
      <span>Night</span>
    </div>
  {/if}
</div>
