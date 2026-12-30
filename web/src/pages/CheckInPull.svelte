<script lang="ts">
  import { SignedOutError } from '../lib/api';
  import { CheckInScale, Clock, Cues, CueText, GlpText, Notes } from '../lib/presentation';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import { ALL_MOODS, type Cue, type Mood } from '../lib/types';
  import { lightClass } from '../components/Landscape.svelte';
  import { Icon } from '../components/shared';

  let cues = $state<Cue[]>([]);
  let mood = $state<Mood | null>(null);
  let ateLately = $state<boolean | null>(null); // only decides whether to suggest eating; never sent or kept
  let level = $state(0); // 0 until someone moves the flower, so nobody saves an answer they didn't give
  let busy = $state(false);
  let error = $state(false);

  const word = $derived(level === 0 ? 'Slide to open it' : CheckInScale.word(level));
  const painted = $derived(appState.look === 'Garden');

  /** Without permission, only the tags Salus has always had. */
  const moods = $derived<readonly Mood[]>(appState.keepsAnswers ? ALL_MOODS : ['Stressed', 'Bored']);
  const bodyCues = $derived(Cues.body.filter((c) => appState.keepsAnswers || !Cues.needsPermission(c)));
  const soundsLikeHunger = $derived(Cues.soundsLikeHunger(cues));

  /** The petals lift away, and the flower's heart becomes the sun over the water. */
  async function letGo() {
    try {
      const fn = window.salusGarden?.letGo as (() => Promise<void>) | undefined;
      if (fn) await fn();
    } catch {
      // decoration only: the wave still opens
    }
  }

  function slide(e: Event) {
    const parsed = parseInt((e.currentTarget as HTMLInputElement).value, 10);
    if (!Number.isNaN(parsed)) level = parsed;
  }

  function toggle(c: Cue) {
    cues = cues.includes(c) ? cues.filter((x) => x !== c) : [...cues, c];
  }

  function feel(m: Mood) {
    mood = mood === m ? null : m;
    ateLately = null;
  }

  /** The wave is there for anyone who wants it: with nothing to save, or after saving has failed once. */
  async function ride() {
    if (busy) return;
    appState.waveLevel = level > 0 ? level : null;
    if (level > 0 && !error) {
      await saveThen('/checkin/wave');
      return;
    }
    busy = true;
    await letGo();
    navigate('/checkin/wave');
  }

  async function saveThen(nextPath: string) {
    if (busy || level === 0) return;
    busy = true;
    error = false;
    try {
      await appState.checkIn(level, cues, mood);
      if (nextPath === '/checkin/wave') await letGo();
      navigate(nextPath);
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
      } else {
        error = true;
      }
    } finally {
      busy = false;
    }
  }
  const glp = $derived(appState.asks?.glp ?? null);
  const pickedNames = (list: readonly Cue[]) =>
    list
      .filter((c) => cues.includes(c))
      .map((c) => CueText.of(c))
      .join(', ');
</script>

{#snippet pill(label: string, on: boolean, pick: () => void)}
  <button type="button" class="pill" aria-pressed={on ? 'true' : 'false'} onclick={pick}>
    {#if on}
      <svg class="pill-leaf" viewBox="0 0 22 20" aria-hidden="true">
        <path d="M1 18C2 6 10 1 21 2C21 13 13 19 1 18Z" />
      </svg>
    {/if}{label}
  </button>
{/snippet}

<!-- Folded away until wanted, so the screen stays quiet. What's picked still shows when it's closed. -->
{#snippet cueGroup(title: string, list: readonly Cue[], picked: string)}
  <details>
    <summary>
      <span>
        {title}
        {#if picked.length > 0}
          <span class="muted" style="font-weight:500;display:block">{picked}</span>
        {/if}
      </span>
      <span class="chev" aria-hidden="true"><Icon name="back" size={16} stroke="2.2" /></span>
    </summary>
    <div class="wrap" role="group" aria-label={title}>
      {#each list as cue}
        {@render pill(CueText.of(cue), cues.includes(cue), () => toggle(cue))}
      {/each}
    </div>
  </details>
{/snippet}

{#snippet hungerHint()}
  <div class="card compact sage row" role="status" style="justify-content:space-between;flex-wrap:wrap">
    <span style="font-weight:600">{CueText.soundsLikeHunger}</span><a class="btn chip-btn" href="checkin/eat"
      >I'll go eat</a
    >
  </div>
{/snippet}

<div class="step {painted ? `scenic pull ${lightClass(Clock.hour)}` : ''}">
  <div class="step-body">
    <div class="front">
      {#if painted}
        <salus-scene hour={Clock.text} blur="3.1" zoom="1.34" sunless="" aria-hidden="true"></salus-scene>
      {/if}
      <a class="btn icon-btn" href="checkin" aria-label="Back"><Icon name="back" size={20} stroke="2.2" /></a>
      <h1 class="heading">What's the pull like?</h1>
      <p class="body">Slide, and let it open until it feels right.</p>

      {#if glp?.quietHunger}
        <div class="card compact sage row" style="justify-content:space-between;flex-wrap:wrap">
          <span style="font-weight:600"
            >{glp.stage === 'Stopped' ? GlpText.returningHint : GlpText.quietHint}</span
          ><a class="btn chip-btn" href="checkin/eat">I'll go eat</a>
        </div>
      {/if}

      <flower-drag>
        <craving-flower {level} aria-hidden="true"></craving-flower>
        {#if CheckInScale.showNumbers && level > 0}
          <span class="flower-number" aria-hidden="true">{level}</span>
        {/if}
        <span class="flower-word" aria-hidden="true">{word}</span>
        <span class="flower-track" style="--at:{level * 10}%" aria-hidden="true"></span>
        <input
          type="range"
          min="0"
          max="10"
          step="1"
          value={level}
          oninput={slide}
          aria-label="Strength of the craving"
          aria-valuetext={word}
        />
      </flower-drag>
    </div>

    <div class="more">
      <div class="stack" style="--gap:10px">
        <h2 class="label" id="feeling">
          How are you feeling? <span class="muted" style="font-weight:500">Optional</span>
        </h2>
        <div class="wrap" role="group" aria-labelledby="feeling">
          {#each moods as m}
            {@render pill(CueText.ofMood(m), mood === m, () => feel(m))}
          {/each}
        </div>
      </div>
      {#if Cues.unclear(mood)}
        <div class="stack" style="--gap:10px">
          <h2 class="label" id="last-ate">{CueText.lastAte}</h2>
          <div class="wrap" role="group" aria-labelledby="last-ate">
            {@render pill('In the last couple of hours', ateLately === true, () => (ateLately = true))}
            {@render pill('Longer ago, or not sure', ateLately === false, () => (ateLately = false))}
          </div>
        </div>
        {#if ateLately === false && !soundsLikeHunger}
          {@render hungerHint()}
        {/if}
      {/if}
      <div class="faq cues">
        {@render cueGroup('Anything around you?', Cues.outside, pickedNames(Cues.outside))}
        {@render cueGroup('Anything in your body?', bodyCues, pickedNames(bodyCues))}
      </div>
      {#if soundsLikeHunger}
        {@render hungerHint()}
      {/if}

      <p class="small" style="font-weight:600">{Notes.hunger}</p>
    </div>

    <div class="pair">
      {#if error}
        <p class="error" role="alert">
          Couldn't save that. Check your connection and try again, or ride the wave anyway.
        </p>
      {/if}
      <button
        type="button"
        class="btn btn-primary quiet"
        disabled={level === 0 || busy}
        onclick={() => saveThen('/checkin/done')}
      >
        Just note it
      </button>
      <button type="button" class="btn btn-primary" disabled={busy} onclick={ride}>Ride the wave</button>
    </div>
    <a class="btn btn-plain muted small support" href="support">Find support</a>
  </div>
</div>
