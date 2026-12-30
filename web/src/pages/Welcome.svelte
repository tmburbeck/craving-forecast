<script lang="ts">
  import { onMount } from 'svelte';
  import Landscape from '../components/Landscape.svelte';
  import { Brand, Icon, Logo, type IconName } from '../components/shared';
  import { DayLandscape } from '../lib/presentation';
  import { setTitle } from '../lib/router.svelte';

  setTitle('Welcome · Salus');

  const SLIDES: readonly { title: string; body: string }[] = [
    {
      title: 'Know your cravings before they arrive',
      body: 'For people who are tired of logging what they eat. No food diary, nothing to count. Check in now and then, and Salus learns when cravings tend to show up.',
    },
    {
      title: 'A gentle heads-up, right on time',
      body: "Salus watches the clock so you don't have to. Before each craving window you get one idea that fits. If you're hungry, it always says to eat.",
    },
    {
      title: 'It learns you, privately',
      body: 'Start with a one-minute quiz, then check in when you like. Each check-in makes the forecast more yours, and your details stay coarse.',
    },
  ];

  const PRIVACY: readonly { icon: IconName; text: string }[] = [
    { icon: 'moon', text: 'Sleep saved in a word or two, never hours' },
    { icon: 'calendar', text: 'No calendar or health data needed on the web' },
    { icon: 'check', text: 'Nothing to catch up on if you miss a day' },
  ];

  let slide = $state(0);

  onMount(() => {
    try {
      localStorage.setItem('salus.seenWelcome', '1');
    } catch {
      // ignore storage errors
    }
  });
</script>

<div class="narrow stack" style="--gap:24px">
  <div class="row between">
    <Brand />
    <a class="btn btn-plain" href="/signup">Skip</a>
  </div>

  <div class="fill stack" style="--gap:28px">
    <div
      class={slide === 0 ? 'art scene light-day' : 'art'}
      aria-hidden={slide === 0 ? 'false' : 'true'}
    >
      {#if slide === 0}
        <div
          role="img"
          aria-label="A day drawn as hills, rising in the afternoon and again in the evening"
        >
          <Landscape forecast={DayLandscape.example} hour={13.5} />
        </div>
      {:else if slide === 1}
        <div class="card compact row" style="align-items:flex-start;--gap:12px">
          <Logo size={38} />
          <div class="stack grow" style="--gap:2px">
            <div class="row between">
              <span class="small" style="font-weight:600">Salus</span><span class="tiny muted"
                >2:30 PM</span
              >
            </div>
            <span class="small" style="font-weight:600;font-size:16px"
              >Afternoon slump in 30 minutes</span
            >
            <span class="small body">If you're hungry, eat. One idea: yogurt with berries.</span>
          </div>
        </div>
        <div class="card compact small body" style="opacity:.75;margin:0 14px">
          How was today? A few taps, or skip it.
        </div>
      {:else}
        {#each PRIVACY as item (item.icon)}
          <div class="card compact row">
            <span style="color:var(--link)"><Icon name={item.icon} /></span>
            <span style="font-weight:600;font-size:16px">{item.text}</span>
          </div>
        {/each}
      {/if}
    </div>

    <div class="stack" style="--gap:10px" aria-live="polite">
      <h1 class="heading">{SLIDES[slide].title}</h1>
      <p class="body">{SLIDES[slide].body}</p>
    </div>
  </div>

  <div class="stack" style="--gap:14px">
    <div class="dots" aria-label="Slide {slide + 1} of {SLIDES.length}">
      {#each SLIDES as _, i (i)}
        <span class={i === slide ? 'on' : ''}></span>
      {/each}
    </div>
    <div class="row" style="--gap:10px">
      {#if slide > 0}
        <button
          type="button"
          class="btn icon-btn"
          aria-label="Previous slide"
          onclick={() => slide--}
        >
          <Icon name="back" size={18} stroke="2.2" />
        </button>
      {/if}
      {#if slide < SLIDES.length - 1}
        <button type="button" class="btn btn-primary" onclick={() => slide++}>Next</button>
      {:else}
        <a class="btn btn-primary" href="/signup">Get started</a>
      {/if}
    </div>
    <a class="btn btn-plain" href="/signin">I already have an account</a>
    <a class="btn btn-plain muted" href="/help" style="margin-top:-8px">How does Salus work?</a>
    <a class="btn btn-plain muted small" href="/support" style="margin-top:-14px">Find support</a>
  </div>
</div>
