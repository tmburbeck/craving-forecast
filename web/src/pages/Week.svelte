<script lang="ts">
  import { onMount, tick } from 'svelte';
  import { api, SignedOutError } from '../lib/api';
  import { DayLandscape, storyArtFor, TimeText, WeeklyText } from '../lib/presentation';
  import { navigate, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import type { StoryDto } from '../lib/types';
  import StoryGarden from '../components/StoryGarden.svelte';
  import StoryPicture from '../components/StoryPicture.svelte';
  import { Icon } from '../components/shared';

  setTitle('Your week · Salus');

  let story = $state<StoryDto | null>(null);
  let at = $state(0);
  let error = $state(false);
  let busy = $state(false);
  let failed = $state(false);
  let titleEl = $state<HTMLHeadingElement | undefined>();

  const slide = $derived(story && story.slides.length > 0 ? story.slides[at] : null);
  const last = $derived(story ? at === story.slides.length - 1 : false);
  const art = $derived(slide ? storyArtFor(slide, appState.look) : null);
  const storyLight = $derived(art ? DayLandscape.lightAt(art.hour).toLowerCase() : 'dawn');

  async function load() {
    error = false;
    try {
      const fetched = await api.getWeek();
      story = fetched;
      if (fetched.slides.length > 0) {
        await show(0);
      }
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
      } else {
        error = true;
      }
    }
  }

  async function tryIt(yes: boolean) {
    if (busy) return;
    busy = true;
    failed = false;
    try {
      const next = await api.tryExperiment(yes);
      story = next;
      at = Math.max(0, next.slides.length - 1);
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
      } else {
        failed = true;
      }
    } finally {
      busy = false;
    }
  }

  function onKey(e: KeyboardEvent) {
    if (e.key === 'Escape') navigate('/insights');
    else if (e.key === 'ArrowRight') void go(1);
    else if (e.key === 'ArrowLeft') void go(-1);
  }

  async function go(by: number) {
    if (!story) return;
    const to = at + by;
    if (to >= 0 && to < story.slides.length) {
      await show(to);
    }
  }

  /** Each slide is a new screen, so its title is read out and the arrow keys work straight away. */
  async function show(slideIndex: number) {
    if (!story || story.slides.length === 0) return;
    at = slideIndex;
    await tick();
    titleEl?.focus();
  }

  onMount(() => {
    void load();
  });
</script>

<!-- The weekly look back as a few full-screen slides. Nothing moves on by itself: a tap, the buttons or the arrow keys do that. -->
{#if story && slide && art}
  <!-- svelte-ignore a11y_no_static_element_interactions -->
  <div class="story light-{storyLight}" onkeydown={onKey}>
    <div class="story-frame">
      <div class="story-top">
        <div class="story-bars" role="img" aria-label="Slide {at + 1} of {story.slides.length}">
          {#each story.slides as _, i}
            <span class={i <= at ? 'seen' : undefined}></span>
          {/each}
        </div>
        <a class="btn icon-btn" href="/insights" aria-label="Close">
          <Icon name="close" size={20} stroke="2.2" />
        </a>
      </div>

      <StoryGarden {art} />
      {#key at}
        <div class="story-slide">
          <StoryPicture {art} />
          <div class="story-words">
            {#if slide.scene === 'Focus'}
              <p class="story-kicker">{WeeklyText.focusCaption}</p>
            {/if}
            <h1 class="hero" tabindex="-1" bind:this={titleEl}>{slide.title}</h1>
            {#if slide.scene === 'Opening'}
              <p class="story-kicker">{TimeText.days(story.from, story.to)}</p>
            {/if}
            {#if slide.scene === 'Working'}
              <ul class="ideas story-list">
                {#each slide.lines as x}
                  <li>{x}</li>
                {/each}
              </ul>
            {:else}
              {#each slide.lines as x}
                <p>{x}</p>
              {/each}
            {/if}
            {#if slide.scene === 'Focus' && story.offer}
              <div class="story-try" role="status">
                {#if story.trying == null}
                  <button
                    type="button"
                    class="btn story-btn go"
                    disabled={busy}
                    onclick={() => tryIt(true)}>{WeeklyText.try}</button
                  >
                {:else}
                  <p><b>{WeeklyText.trying}</b></p>
                  <button
                    type="button"
                    class="btn story-undo"
                    disabled={busy}
                    onclick={() => tryIt(false)}>{WeeklyText.stopTrying}</button
                  >
                {/if}
                {#if failed}
                  <p role="alert">That didn't go through. Check your connection and try again.</p>
                {/if}
              </div>
            {/if}
            {#if slide.clouds}
              <div>
                <ul class="story-clouds" aria-label={slide.title}>
                  {#each slide.clouds as c}
                    <li class="size-{c.size}">{c.text}</li>
                  {/each}
                </ul>
                <answer-art clouds="" aria-hidden="true"></answer-art>
              </div>
            {/if}
          </div>
        </div>
      {/key}

      <!-- For a tap anywhere, as in other apps' stories. The buttons below do the same for everyone else. -->
      <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
      <div class="story-taps" aria-hidden="true">
        <span onclick={() => go(-1)}></span><span onclick={() => go(1)}></span>
      </div>

      <div class="story-foot">
        {#if at > 0}
          <button type="button" class="btn story-btn" onclick={() => go(-1)}>Back</button>
        {/if}
        {#if last}
          <a class="btn story-btn go" href="/insights">Done</a>
        {:else}
          <button type="button" class="btn story-btn go" onclick={() => go(1)}>Next</button>
        {/if}
      </div>
    </div>
  </div>
{:else if story !== null || error}
  <div class="step">
    <div class="step-body">
      <a class="btn icon-btn" href="/insights" aria-label="Close">
        <Icon name="close" size={20} stroke="2.2" />
      </a>
      <h1 class="heading">{error ? "Couldn't open your week" : 'Nothing to look back on yet'}</h1>
      <p class="lead">
        {error
          ? 'Check your connection and try again.'
          : "Once you've answered on a few days of a full week, it's here the Monday after."}
      </p>
      {#if error}
        <div class="step-end">
          <button type="button" class="btn btn-primary" onclick={load}>Try again</button>
        </div>
      {/if}
    </div>
  </div>
{/if}
