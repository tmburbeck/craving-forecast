<script lang="ts">
  import { onDestroy } from 'svelte';
  import { SignedOutError } from '../lib/api';
  import { GLP_MOST_MEALS, GlpText, MealReminders, TimeText } from '../lib/presentation';
  import { navigate, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import { ALL_GLP_STAGES, type GlpStage } from '../lib/types';
  import GlpAsk from '../components/GlpAsk.svelte';
  import GlpCare from '../components/GlpCare.svelte';
  import NotificationsCard from '../components/NotificationsCard.svelte';

  setTitle('With your medicine · Salus');

  let picked = $state<GlpStage | null>(null);
  let busy = $state(false);
  let confirming = $state(false);
  let error = $state(false);

  const forecast = $derived(appState.forecast);
  const mode = $derived(appState.asks?.glp ?? null);
  const mealChoices = $derived(
    forecast && mode
      ? MealReminders.choices(forecast).map((hour) => ({
          hour,
          on: mode.mealHours.includes(hour),
        }))
      : []
  );

  async function turnOff() {
    await appState.setGlp(null);
    confirming = false;
    picked = null;
  }

  async function run(action: () => Promise<void>) {
    if (busy) return;
    busy = true;
    error = false;
    try {
      await action();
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

  onDestroy(() => {
    appState.comfortGiven = null;
  });
</script>

{#if forecast}
  <div class="wide stack" style="--gap:24px">
    {#if mode}
      <div class="stack" style="--gap:8px">
        <p class="caps">GLP-1 mode · {GlpText.label(mode.stage)}</p>
        <h1 class="heading">{GlpText.heading(mode.stage)}</h1>
        <p class="body">{GlpText.lead(mode.stage)}</p>
      </div>
      <div class="columns">
        <div class="col">
          {#if mode.stage !== 'Stopped'}
            <GlpAsk glp={mode} always={true} />
          {/if}
          <section class="card sprig stack" style="--gap:8px" aria-labelledby="ideas-title">
            <h2 class="title" id="ideas-title">A few ideas</h2>
            <ul class="ideas body">
              {#each GlpText.ideas(mode.stage) as idea}
                <li>{idea}</li>
              {/each}
            </ul>
            {#if mode.relearning}
              <p class="small body">{GlpText.forecast(mode.stage)}</p>
            {/if}
            <p class="small body">
              If you're skipping meals on purpose, or eating feels frightening,
              <a href="/support">find support</a>.
            </p>
          </section>
          <section class="card stack" style="--gap:12px" aria-labelledby="meals-title">
            <div class="stack" style="--gap:4px">
              <h2 class="title" id="meals-title">Meal reminders</h2>
              <p class="body">{GlpText.meals}</p>
            </div>
            <div class="wrap" role="group" aria-labelledby="meals-title">
              {#each mealChoices as { hour, on }}
                <button
                  type="button"
                  class="pill"
                  aria-pressed={on ? 'true' : 'false'}
                  disabled={busy || (!on && mode.mealHours.length >= GLP_MOST_MEALS)}
                  onclick={() =>
                    run(() =>
                      appState.setMeals(
                        on ? mode.mealHours.filter((h) => h !== hour) : [...mode.mealHours, hour]
                      )
                    )}>{TimeText.hour(hour)}</button
                >
              {/each}
            </div>
          </section>
          {#if mode.mealHours.length > 0}
            <NotificationsCard settings={true} />
          {/if}
        </div>
        <div class="col">
          <GlpCare />
          <section class="card soft stack" style="--gap:12px" aria-labelledby="stage-title">
            <h2 class="title" id="stage-title">Has something changed?</h2>
            <p class="body">Pick where you are now. There's no need to say why.</p>
            <div class="wrap" role="group" aria-labelledby="stage-title">
              {#each ALL_GLP_STAGES as stage}
                <button
                  type="button"
                  class="pill"
                  aria-pressed={stage === mode.stage ? 'true' : 'false'}
                  disabled={busy}
                  onclick={() => run(() => appState.setGlp(stage))}>{GlpText.label(stage)}</button
                >
              {/each}
            </div>
            {#if confirming}
              <p style="font-weight:600">{GlpText.turnOff}</p>
              <div class="wrap">
                <button type="button" class="pill" disabled={busy} onclick={() => run(turnOff)}
                  >Turn off and erase</button
                >
                <button
                  type="button"
                  class="pill"
                  disabled={busy}
                  onclick={() => (confirming = false)}>Keep it on</button
                >
              </div>
            {:else}
              <button
                type="button"
                class="btn btn-plain muted"
                style="align-self:flex-start;padding-left:0"
                onclick={() => (confirming = true)}>Turn GLP-1 mode off</button
              >
            {/if}
          </section>
        </div>
      </div>
    {:else}
      <div class="stack" style="--gap:8px">
        <h1 class="heading">{GlpText.startTitle}</h1>
        <p class="body">{GlpText.startLead}</p>
      </div>
      <div class="columns">
        <div class="col">
          <section class="card sprig stack" style="--gap:8px" aria-labelledby="what-title">
            <h2 class="title" id="what-title">What changes</h2>
            <ul class="ideas body">
              {#each GlpText.whatChanges as change}
                <li>{change}</li>
              {/each}
            </ul>
          </section>
          <section class="card soft stack" style="--gap:12px" aria-labelledby="start-title">
            <h2 class="title" id="start-title">Where are you with it?</h2>
            <div class="wrap" role="group" aria-labelledby="start-title">
              {#each ALL_GLP_STAGES as stage}
                <button
                  type="button"
                  class="pill"
                  aria-pressed={picked === stage ? 'true' : 'false'}
                  disabled={busy}
                  onclick={() => (picked = stage)}>{GlpText.label(stage)}</button
                >
              {/each}
            </div>
            <p class="body">{GlpText.keeps} <a href="/privacy">Privacy policy</a></p>
            <button
              type="button"
              class="btn btn-primary"
              disabled={busy || picked === null}
              onclick={() => run(() => appState.setGlp(picked))}>Turn on GLP-1 mode</button
            >
          </section>
        </div>
        <div class="col"><GlpCare /></div>
      </div>
    {/if}
    {#if error}
      <p class="error" role="alert">That didn't go through. Check your connection and try again.</p>
    {/if}
  </div>
{/if}
