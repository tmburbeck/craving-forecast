<script lang="ts">
  import { Clock } from '../lib/presentation';
  import { appState } from '../lib/state.svelte';
  import { lightClass } from '../components/Landscape.svelte';

  const painted = $derived(appState.look === 'Garden');
</script>

<!-- The same ending whatever someone chose: eating is as complete an answer as any other. -->
<div class="step soft {painted ? `scenic noticed-view ${lightClass(Clock.hour)}` : 'light-day'}">
  {#if painted}
    <salus-scene hour={Clock.golden} water=".74" aria-hidden="true"></salus-scene>
  {/if}
  <div class="step-body">
    {#if !painted}
      <svg class="seedling" viewBox="-110 -110 220 220" aria-hidden="true">
        <defs>
          <linearGradient id="seedling-leaf" x1="0" x2="1" y1="0" y2="1">
            <stop offset="0" style="stop-color:var(--leaf-2)" />
            <stop offset="1" style="stop-color:var(--leaf)" />
          </linearGradient>
        </defs>
        <path
          d="M94 -4C98 34 66 90 8 95C-46 98 -92 60 -96 8C-98 -44 -58 -92 -4 -96C52 -98 90 -52 94 -4Z"
          style="fill:var(--sage)"
        />
        <path
          d="M-88 44C-50 34 -20 38 0 36C30 34 60 42 89 36C80 72 50 96 0 96C-48 96 -76 76 -88 44Z"
          style="fill:var(--soil)"
        />
        <path
          d="M-84 54C-44 46 40 52 84 50M-74 68C-30 60 30 68 74 64"
          fill="none"
          style="stroke:var(--soil-line)"
          opacity=".35"
        />
        <path
          d="M0 38C-2 54 4 62 0 84M0 50C-12 58 -22 58 -34 70M0 54C12 60 22 62 32 74M-14 58C-18 66 -16 72 -20 80"
          fill="none"
          style="stroke:var(--soil-line)"
          stroke-width="2"
          stroke-linecap="round"
          opacity=".8"
        />
        <path class="stem" pathLength="1" d="M0 40C4 16 -4 0 0 -22" />
        <g class="pair-1">
          <path d="M0 -20C-8 -56 -38 -72 -70 -66C-64 -34 -36 -12 0 -20Z" fill="url(#seedling-leaf)" />
          <path
            class="veins"
            d="M0 -20C-24 -34 -44 -52 -64 -63M-18 -31L-22 -48M-32 -42L-38 -60M-20 -32L-38 -30M-35 -44L-52 -46"
          />
        </g>
        <g class="pair-2">
          <path d="M0 4C6 -24 30 -40 60 -36C56 -8 32 10 0 4Z" fill="url(#seedling-leaf)" />
          <path
            class="veins"
            d="M0 4C20 -8 38 -22 54 -33M16 -6L18 -21M30 -16L36 -30M18 -7L33 -6M33 -18L47 -18"
          />
        </g>
        <path
          d="M-88 44C-50 34 -20 38 0 36C30 34 60 42 89 36"
          fill="none"
          style="stroke:var(--plant-2)"
          stroke-width="5"
          stroke-linecap="round"
        />
      </svg>
    {/if}
    <h1 class="heading">Noticed.</h1>
    <p class="lead body">That's all there is to do. Salus learns a little from each check-in.</p>
    {#if appState.helpedBefore}
      <p class="body">{appState.helpedBefore}</p>
    {/if}
    {#if appState.choiceKept}
      <p class="body">
        Open Salus again in a little while and it will ask one small question about how it felt.
      </p>
    {/if}
    <div class="step-end"><a class="btn btn-primary" href="today">Back to my day</a></div>
  </div>
</div>
