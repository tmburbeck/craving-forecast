<script lang="ts">
  const STALK =
    'M160 1200C190 1000 130 760 160 560C150 480 190 420 172 372C150 320 186 290 172 254C158 220 180 190 172 168C160 120 186 80 206 34';
  const BUD = 'M0 0C8 -18 28 -18 42 0C28 16 8 14 0 0Z';

  interface Props {
    options: readonly string[];
    /** The question these answer, for screen readers. */
    label: string;
    leaves?: boolean;
    /** Called once with the index of the picked answer, after they have all blown away. */
    onPick: (index: number) => void | Promise<void>;
  }

  let { options, label, leaves = false, onPick }: Props = $props();

  let host: HTMLDivElement | undefined = $state();
  let picked = false;

  async function pick(i: number) {
    if (picked) return;
    picked = true;
    try {
      if (host && window.salusGarden?.blowAway) {
        await window.salusGarden.blowAway(host, i);
      }
    } catch {
      // decoration only: the answer still counts
    }
    await onPick(i);
  }
</script>

<div class="choices {leaves ? 'leaves' : 'clouds'}" role="group" aria-label={label} bind:this={host}>
  {#if leaves}
    <svg class="stalk" aria-hidden="true">
      <g transform="translate(0 30)">
        <path class="stem" pathLength="1" d={STALK} />
        <path class="lit" pathLength="1" d={STALK} transform="translate(-1.6 0)" />
        <g transform="translate(206 34) rotate(-62)"><path class="leaf-2" d={BUD} /></g>
        <g transform="translate(176 100) rotate(20)"><path class="leaf-1" d={BUD} /></g>
      </g>
    </svg>
  {/if}
  {#each options as option, i}
    <button type="button" class="choice" style="--i:{i}" onclick={() => pick(i)}>
      <span>{option}</span>
    </button>
  {/each}
  <answer-art clouds={leaves ? undefined : ''} aria-hidden="true"></answer-art>
</div>
