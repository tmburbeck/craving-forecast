<script lang="ts">
  import { tick } from 'svelte';
  import { Clock, drawPlant, LoopText, Swell, type Plant } from '../lib/presentation';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import type { LoopChoice, SalusLook } from '../lib/types';
  import { lightClass } from '../components/Landscape.svelte';
  import PlantArt from '../components/PlantArt.svelte';
  import { Choices } from '../components/shared';

  const PICKS: readonly LoopChoice[] = ['Ate', 'Waited', 'Skipped'];
  const ANSWERS: readonly string[] = PICKS.map((c) => LoopText.choices[c]);

  function grown(look: SalusLook): { left: string; plant: Plant }[] {
    return [
      { left: 'left:7%', plant: drawPlant(0.1, 'Grass', 120, 1, false, look) },
      { left: 'left:16%', plant: drawPlant(0.25, 'Grass', 84, 2, false, look) },
      { left: 'left:84%', plant: drawPlant(0.4, 'Grass', 96, 1, false, look) },
      { left: 'left:93%', plant: drawPlant(0.55, 'Flower', 66, 2, false, look) },
    ];
  }

  const GARDEN_REEDS = grown('Garden');
  const DUNE_REEDS = grown('Ocean');

  const painted = $derived(appState.look === 'Garden');
  const light = $derived(painted ? `scenic ${lightClass(Clock.hour)}` : 'light-day');
  const reeds = $derived(appState.look === 'Ocean' ? DUNE_REEDS : GARDEN_REEDS);

  let headingEl = $state<HTMLHeadingElement | undefined>();
  let part = $state(0);
  let paused = $state(false);

  function choose(pick: number) {
    appState.noteChoice(PICKS[pick]);
    navigate('/checkin/done');
  }

  async function next() {
    part += 1;
    await tick();
    headingEl?.focus(); // the words change in place, so move focus to the new heading, as a new page would
  }

  const BACK_CREST = Swell.back.crest();
  const MIDDLE_CREST = Swell.middle.crest();
  const FRONT_CREST = Swell.front.crest();
  const fmt2 = (v: number) => Number(v.toFixed(2)).toString();
</script>

{#snippet swellLines(s: Swell, crest: string)}
  {#each Array.from({ length: s.lines }, (_, i) => i) as i}
    <path class="line" d={crest} transform="translate(0 {8 + i * 12})" opacity={fmt2(s.fade(i))} />
  {/each}
{/snippet}

<!-- A few slow breaths, then a choice. All of the movement is timed by CSS, so Pause stops every part of it at once.
     The choice is kept only by someone who has said yes to that. -->
<div class="step wave {light} {paused ? 'paused' : ''}">
  {#if painted}
    <salus-scene hour={Clock.golden} water=".565" breathing="" aria-hidden="true"></salus-scene>
  {:else}
    <div class="sea" aria-hidden="true">
      <div class="swell back">
        <svg><path class="water" d="{BACK_CREST}V1400H0Z" />{@render swellLines(Swell.back, BACK_CREST)}</svg>
      </div>
      <div class="reeds">
        {#each reeds as item}
          <PlantArt plant={item.plant} place="{item.left};bottom:0" />
        {/each}
      </div>
      <div class="swell middle">
        <svg><path class="water" d="{MIDDLE_CREST}V1400H0Z" />{@render swellLines(Swell.middle, MIDDLE_CREST)}</svg>
      </div>
      <div class="swell front">
        <svg><path class="water" d="{FRONT_CREST}V1400H0Z" />{@render swellLines(Swell.front, FRONT_CREST)}</svg>
      </div>
    </div>
  {/if}

  <div class="step-body">
    <div class="row between">
      <a class="btn chip-btn" href="today">Leave</a>
      <button type="button" class="btn chip-btn pause" onclick={() => (paused = !paused)}>
        {paused ? 'Resume' : 'Pause'}
      </button>
    </div>
    {#if part === 0}
      <h1 class="heading" tabindex="-1" bind:this={headingEl}>
        <span class="visually-hidden">Breathe slowly, in and out</span>
        <span class="breath" aria-hidden="true">
          <span class="in">Breathe in</span><span class="out">Breathe out</span><span class="slow"
            >Breathe slowly</span
          >
        </span>
      </h1>
      <p class="lead">Notice the craving. There's nothing to fix.</p>
    {:else if part === 1}
      <h1 class="heading" tabindex="-1" bind:this={headingEl}>Picture eating it</h1>
      <p class="lead">The first bite. The last one. How do you feel a little later?</p>
    {:else}
      <h1 class="heading" tabindex="-1" bind:this={headingEl}>What would you like?</h1>
      <p class="lead">Every answer is a complete one. If you're hungry, eat.</p>
      <Choices label="What would you like?" options={ANSWERS} onPick={choose} />
    {/if}
    {#if part < 2}
      <div class="step-end">
        <button type="button" class="btn btn-primary light" onclick={next}>When you're ready</button>
      </div>
    {/if}
  </div>
</div>
