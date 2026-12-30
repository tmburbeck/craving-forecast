<script lang="ts">
  import { appState } from '../lib/state.svelte';
  import { VestaText } from './VestaCard.svelte';

  interface Props {
    hour: number;
  }

  let { hour }: Props = $props();

  const RISE = Array.from({ length: 41 }, (_, i) => Math.trunc(7 * Math.sin(i / 5.0 - 1.5))).join(' ');
</script>

<!-- Vesta in her corner of the garden. In the garden look she stands on a painted hill that goes on under the chat.
     On the ocean the hills are drawn, in the colors of the light around her. -->
{#if appState.look !== 'Ocean'}
  <div class="vesta-land" aria-hidden="true">
    <salus-scene {hour} along=".16" ridge={RISE} lends-sky="" scrolls=""></salus-scene>
  </div>
  <div class="vesta-scene painted">
    <img src="/art/vesta-garden.webp" alt={VestaText.portrait} width="484" height="840" />
  </div>
{:else}
  <div class="vesta-scene">
    <svg viewBox="-1105 0 2600 192" aria-hidden="true">
      <circle cx="284" cy="78" r="76" opacity=".16" style="fill:var(--sunlit)" />
      <circle cx="284" cy="78" r="54" opacity=".22" style="fill:var(--sunlit)" />
      <path d="M-1400 126C-1200 100 -1000 146 -800 126S-500 100 -350 120 -60 156 0 126C60 96 110 132 180 114s130-28 210 4S640 92 800 116 1300 90 1800 118V192H-1400z" style="fill:var(--far-hill)" />
      <path d="M-1400 162C-1200 136 -1000 182 -800 162S-500 136 -350 156 -60 192 0 162C90 132 160 172 240 154s110-14 150-4S640 136 800 154 1300 130 1800 152V192H-1400z" style="fill:var(--hill-low)" />
      <path d="M-1400 172C-1200 146 -1000 192 -800 172S-500 146 -350 166 -60 202 0 172C90 142 160 182 240 164s110-14 150-4S640 146 800 164 1300 140 1800 162" fill="none" opacity=".35" style="stroke:var(--contour)" />
      <path d="M44 180V134" fill="none" stroke-width="2" stroke-linecap="round" style="stroke:var(--plant-1)" />
      <path d="M44 175.4c-4.1 -10.6 -11.7 -10.6 -13.8 -8.7c1 6.9 6.9 9.2 13.8 8.7zM44 175.4c4.1 -10.6 11.7 -10.6 13.8 -8.7c-1 6.9 -6.9 9.2 -13.8 8.7zM44 167.6c-3.6 -9.3 -10.2 -9.3 -12.1 -7.7c1 6.1 6.1 8.1 12.1 7.7zM44 167.6c3.6 -9.3 10.2 -9.3 12.1 -7.7c-1 6.1 -6.1 8.1 -12.1 7.7zM44 159.8c-3.1 -8.0 -8.8 -8.0 -10.5 -6.6c1 5.2 5.2 7.0 10.5 6.6zM44 159.8c3.1 -8.0 8.8 -8.0 10.5 -6.6c-1 5.2 -5.2 7.0 -10.5 6.6zM44 151.9c-2.6 -6.8 -7.5 -6.8 -8.8 -5.6c1 4.4 4.4 5.9 8.8 5.6zM44 151.9c2.6 -6.8 7.5 -6.8 8.8 -5.6c-1 4.4 -4.4 5.9 -8.8 5.6zM44 144.1c-2.3 -5.8 -6.4 -5.8 -7.6 -4.8c1 3.8 3.8 5.1 7.6 4.8zM44 144.1c2.3 -5.8 6.4 -5.8 7.6 -4.8c-1 3.8 -3.8 5.1 -7.6 4.8z" style="fill:var(--plant-1)" />
      <g style="fill:var(--bloom)"><circle cx="48.5" cy="131" r="3.6" /><circle cx="46.2" cy="134.9" r="3.6" /><circle cx="41.8" cy="134.9" r="3.6" /><circle cx="39.5" cy="131" r="3.6" /><circle cx="41.8" cy="127.1" r="3.6" /><circle cx="46.2" cy="127.1" r="3.6" /></g>
      <circle cx="44" cy="131" r="3.4" style="fill:var(--pollen)" />
      <path d="M84 178V150" fill="none" stroke-width="2" stroke-linecap="round" style="stroke:var(--plant-2)" />
      <path d="M84 175.2c-2.7 -6.9 -7.6 -6.9 -9.0 -5.7c1 4.5 4.5 6.0 9.0 5.7zM84 175.2c2.7 -6.9 7.6 -6.9 9.0 -5.7c-1 4.5 -4.5 6.0 -9.0 5.7zM84 170.4c-2.4 -6.1 -6.7 -6.1 -7.9 -5.0c1 4.0 4.0 5.3 7.9 5.0zM84 170.4c2.4 -6.1 6.7 -6.1 7.9 -5.0c-1 4.0 -4.0 5.3 -7.9 5.0zM84 165.7c-2.1 -5.2 -5.7 -5.2 -6.8 -4.3c1 3.4 3.4 4.6 6.8 4.3zM84 165.7c2.1 -5.2 5.7 -5.2 6.8 -4.3c-1 3.4 -3.4 4.6 -6.8 4.3zM84 160.9c-1.7 -4.4 -4.8 -4.4 -5.8 -3.6c1 2.9 2.9 3.8 5.8 3.6zM84 160.9c1.7 -4.4 4.8 -4.4 5.8 -3.6c-1 2.9 -2.9 3.8 -5.8 3.6z" style="fill:var(--plant-2)" />
      <path d="M132 174V136" fill="none" stroke-width="2" stroke-linecap="round" style="stroke:var(--plant-1)" />
      <path d="M132 170.2c-3.4 -8.7 -9.6 -8.7 -11.4 -7.2c1 5.7 5.7 7.6 11.4 7.2zM132 170.2c3.4 -8.7 9.6 -8.7 11.4 -7.2c-1 5.7 -5.7 7.6 -11.4 7.2zM132 163.7c-3.0 -7.7 -8.5 -7.7 -10.0 -6.4c1 5.0 5.0 6.7 10.0 6.4zM132 163.7c3.0 -7.7 8.5 -7.7 10.0 -6.4c-1 5.0 -5.0 6.7 -10.0 6.4zM132 157.3c-2.6 -6.6 -7.3 -6.6 -8.7 -5.5c1 4.3 4.3 5.8 8.7 5.5zM132 157.3c2.6 -6.6 7.3 -6.6 8.7 -5.5c-1 4.3 -4.3 5.8 -8.7 5.5zM132 150.8c-2.2 -5.6 -6.2 -5.6 -7.3 -4.6c1 3.6 3.6 4.9 7.3 4.6zM132 150.8c2.2 -5.6 6.2 -5.6 7.3 -4.6c-1 3.6 -3.6 4.9 -7.3 4.6zM132 144.4c-1.9 -4.8 -5.3 -4.8 -6.3 -4.0c1 3.1 3.1 4.2 6.3 4.0zM132 144.4c1.9 -4.8 5.3 -4.8 6.3 -4.0c-1 3.1 -3.1 4.2 -6.3 4.0z" style="fill:var(--plant-1)" />
      <path d="M168 174V152" fill="none" stroke-width="2" stroke-linecap="round" style="stroke:var(--plant-2)" />
      <path d="M168 171.8c-2.7 -6.9 -7.6 -6.9 -9.0 -5.7c1 4.5 4.5 6.0 9.0 5.7zM168 171.8c2.7 -6.9 7.6 -6.9 9.0 -5.7c-1 4.5 -4.5 6.0 -9.0 5.7zM168 168.1c-2.4 -6.1 -6.7 -6.1 -7.9 -5.0c1 4.0 4.0 5.3 7.9 5.0zM168 168.1c2.4 -6.1 6.7 -6.1 7.9 -5.0c-1 4.0 -4.0 5.3 -7.9 5.0zM168 164.3c-2.1 -5.2 -5.7 -5.2 -6.8 -4.3c1 3.4 3.4 4.6 6.8 4.3zM168 164.3c2.1 -5.2 5.7 -5.2 6.8 -4.3c-1 3.4 -3.4 4.6 -6.8 4.3zM168 160.6c-1.7 -4.4 -4.8 -4.4 -5.8 -3.6c1 2.9 2.9 3.8 5.8 3.6zM168 160.6c1.7 -4.4 4.8 -4.4 5.8 -3.6c-1 2.9 -2.9 3.8 -5.8 3.6z" style="fill:var(--plant-2)" />
      <path d="M372 176V146" fill="none" stroke-width="2" stroke-linecap="round" style="stroke:var(--plant-1)" />
      <path d="M372 173.0c-2.7 -6.9 -7.6 -6.9 -9.0 -5.7c1 4.5 4.5 6.0 9.0 5.7zM372 173.0c2.7 -6.9 7.6 -6.9 9.0 -5.7c-1 4.5 -4.5 6.0 -9.0 5.7zM372 167.9c-2.4 -6.1 -6.7 -6.1 -7.9 -5.0c1 4.0 4.0 5.3 7.9 5.0zM372 167.9c2.4 -6.1 6.7 -6.1 7.9 -5.0c-1 4.0 -4.0 5.3 -7.9 5.0zM372 162.8c-2.1 -5.2 -5.7 -5.2 -6.8 -4.3c1 3.4 3.4 4.6 6.8 4.3zM372 162.8c2.1 -5.2 5.7 -5.2 6.8 -4.3c-1 3.4 -3.4 4.6 -6.8 4.3zM372 157.7c-1.7 -4.4 -4.8 -4.4 -5.8 -3.6c1 2.9 2.9 3.8 5.8 3.6zM372 157.7c1.7 -4.4 4.8 -4.4 5.8 -3.6c-1 2.9 -2.9 3.8 -5.8 3.6z" style="fill:var(--plant-1)" />
      <g transform="translate(284 170) scale(1.28)">
        <path d="M-19 -30h38l2 30h-42z" style="fill:var(--stone)" />
        <path d="M9 -30h10l2 30h-12z" opacity=".55" style="fill:var(--stone-shade)" />
        <rect x="-23" y="-35" width="46" height="6" rx="1.5" style="fill:var(--stone-light)" />
        <rect x="-24" y="-5" width="48" height="7" rx="1.5" style="fill:var(--stone-foot)" />
      </g>
    </svg>
    <img src="/art/vesta.webp" alt={VestaText.portrait} width="420" height="539" />
    <svg viewBox="-1105 0 2600 192" aria-hidden="true">
      <path d="M236 176V140" fill="none" stroke-width="2" stroke-linecap="round" style="stroke:var(--plant-1)" />
      <path d="M236 172.4c-3.2 -8.3 -9.1 -8.3 -10.8 -6.8c1 5.4 5.4 7.2 10.8 6.8zM236 172.4c3.2 -8.3 9.1 -8.3 10.8 -6.8c-1 5.4 -5.4 7.2 -10.8 6.8zM236 166.3c-2.9 -7.3 -8.0 -7.3 -9.5 -6.0c1 4.8 4.8 6.3 9.5 6.0zM236 166.3c2.9 -7.3 8.0 -7.3 9.5 -6.0c-1 4.8 -4.8 6.3 -9.5 6.0zM236 160.2c-2.5 -6.3 -6.9 -6.3 -8.2 -5.2c1 4.1 4.1 5.5 8.2 5.2zM236 160.2c2.5 -6.3 6.9 -6.3 8.2 -5.2c-1 4.1 -4.1 5.5 -8.2 5.2zM236 154.0c-2.1 -5.3 -5.8 -5.3 -6.9 -4.4c1 3.5 3.5 4.6 6.9 4.4zM236 154.0c2.1 -5.3 5.8 -5.3 6.9 -4.4c-1 3.5 -3.5 4.6 -6.9 4.4zM236 147.9c-1.8 -4.6 -5.1 -4.6 -5.9 -3.8c1 3.0 3.0 4.0 5.9 3.8zM236 147.9c1.8 -4.6 5.1 -4.6 5.9 -3.8c-1 3.0 -3.0 4.0 -5.9 3.8z" style="fill:var(--plant-1)" />
      <g style="fill:var(--bloom)"><circle cx="240.5" cy="137" r="3.6" /><circle cx="238.2" cy="140.9" r="3.6" /><circle cx="233.8" cy="140.9" r="3.6" /><circle cx="231.5" cy="137" r="3.6" /><circle cx="233.8" cy="133.1" r="3.6" /><circle cx="238.2" cy="133.1" r="3.6" /></g>
      <circle cx="236" cy="137" r="3.4" style="fill:var(--pollen)" />
      <path d="M330 176V152" fill="none" stroke-width="2" stroke-linecap="round" style="stroke:var(--plant-2)" />
      <path d="M330 173.6c-2.7 -6.9 -7.6 -6.9 -9.0 -5.7c1 4.5 4.5 6.0 9.0 5.7zM330 173.6c2.7 -6.9 7.6 -6.9 9.0 -5.7c-1 4.5 -4.5 6.0 -9.0 5.7zM330 169.5c-2.4 -6.1 -6.7 -6.1 -7.9 -5.0c1 4.0 4.0 5.3 7.9 5.0zM330 169.5c2.4 -6.1 6.7 -6.1 7.9 -5.0c-1 4.0 -4.0 5.3 -7.9 5.0zM330 165.4c-2.1 -5.2 -5.7 -5.2 -6.8 -4.3c1 3.4 3.4 4.6 6.8 4.3zM330 165.4c2.1 -5.2 5.7 -5.2 6.8 -4.3c-1 3.4 -3.4 4.6 -6.8 4.3zM330 161.4c-1.7 -4.4 -4.8 -4.4 -5.8 -3.6c1 2.9 2.9 3.8 5.8 3.6zM330 161.4c1.7 -4.4 4.8 -4.4 5.8 -3.6c-1 2.9 -2.9 3.8 -5.8 3.6z" style="fill:var(--plant-2)" />
      <path d="M258 178q-2-11-9-13 6 4 7 13zM262 178q0-12-1-17-2 6-2 17zM266 178q2-10 9-12-6 4-6 12zM302 178q-2-10-9-12 6 4 7 12zM306 178q0-12 0-16-2 6-2 16zM310 178q2-10 8-13-5 5-5 13z" style="fill:var(--plant-1)" />
      <path d="M-1400 182C-1200 156 -1000 202 -800 182S-500 156 -350 176 -60 198 0 182C100 166 260 170 390 180S640 168 800 178 1300 166 1800 178V192H-1400z" style="fill:var(--soil)" />
      <path d="M-1400 182C-1200 156 -1000 202 -800 182S-500 156 -350 176 -60 198 0 182C100 166 260 170 390 180S640 168 800 178 1300 166 1800 178" fill="none" stroke-width="6" style="stroke:var(--edge)" />
    </svg>
  </div>
{/if}
