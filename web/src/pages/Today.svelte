<script lang="ts">
  import { onDestroy, onMount } from 'svelte';
  import { SignedOutError } from '../lib/api';
  import {
    FollowUps,
    GlpText,
    GoToText,
    Helping,
    HelpText,
    LoopText,
    Notes,
    OutlookBuilder,
    parseDateOnly,
    Replies,
    SleepText,
    TodayText,
  } from '../lib/presentation';
  import { push } from '../lib/push';
  import { navigate } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import CheckoutAsk from '../components/CheckoutAsk.svelte';
  import FullnessAsk from '../components/FullnessAsk.svelte';
  import GlpAsk from '../components/GlpAsk.svelte';
  import GlpOffer from '../components/GlpOffer.svelte';
  import Landscape, { lightClass } from '../components/Landscape.svelte';
  import NotificationsCard from '../components/NotificationsCard.svelte';
  import SleepDot from '../components/SleepDot.svelte';
  import TipCard from '../components/TipCard.svelte';
  import VestaCard from '../components/VestaCard.svelte';
  import { Fold, GrowIn, Icon } from '../components/shared';

  const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

  function weekdayName(ymd: string): string {
    const { year, month, day } = parseDateOnly(ymd);
    return WEEKDAYS[new Date(year, month - 1, day).getDay()];
  }

  let busy = $state(false);
  let look = $state<number | null>(null); // the hour someone dragged to; null follows the clock
  let now = $state(new Date());
  let pushOn = $state(push.on);

  async function run(action: () => Promise<void>, quiet = false) {
    if (busy) return;
    busy = !quiet;
    try {
      await action();
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
      } else {
        appState.notice = Replies.failed;
      }
    } finally {
      if (!quiet) busy = false;
    }
  }

  onMount(() => {
    const unsubPush = push.subscribe((on) => {
      pushOn = on;
    });

    // Someone may leave Today open for hours, so the sun moves on, and a new day or the evening checkout turns up by itself.
    let minute = 0;
    const timer = window.setInterval(async () => {
      minute += 1;
      // Quietly: someone who isn't looking doesn't need to hear that a check didn't get through.
      try {
        if (appState.isStale) {
          await appState.load();
        } else if (minute % 10 === 0) {
          await appState.refreshAsks();
        }
      } catch {
        // ignore background refresh error
      }
      now = new Date();
    }, 60_000);

    // Left open overnight: get the new day's forecast.
    if (appState.forecast !== null && !appState.isToday) {
      void run(() => appState.load());
    } else {
      void run(() => appState.refreshAsks(), true);
    }

    return () => {
      unsubPush();
      window.clearInterval(timer);
    };
  });

  onDestroy(() => {
    appState.comfortGiven = null;
    appState.wentWell = null;
  });

  const view = $derived.by(() => {
    const f = appState.forecast;
    if (!f) return null;
    const hour = look ?? now.getHours() + now.getMinutes() / 60;
    const outlook = OutlookBuilder.for(f, now, pushOn && appState.sendsNextNudge);
    const { headline, detail } =
      look !== null
        ? OutlookBuilder.at(f, Math.trunc(look))
        : { headline: outlook.headline, detail: outlook.detail };
    const card = OutlookBuilder.cardFor(f, now);
    const fromQuiz = f.personalShare < 0.1;
    const cardLine = card.line(fromQuiz);
    return { f, hour, headline, detail, card, fromQuiz, cardLine };
  });
  const followUp = $derived(appState.asks?.followUp ?? null);
  const wentWell = $derived(appState.wentWell);
  const glpMode = $derived(appState.asks?.glp ?? null);
</script>

{#if view}
  <div class="today {lightClass(view.hour)}">
    <section class="sky" aria-label="Your day">
      <div class="sky-text">
        <div class="sky-top">
          <span>{weekdayName(view.f.date)}</span>
          {#if look !== null}
            <button type="button" class="back-now" onclick={() => (look = null)}>Back to now</button>
          {:else}
            <SleepDot sleep={view.f.sleep} />
          {/if}
        </div>
        <h1 class="hero">{view.headline}</h1>
        <p class="detail">{view.detail}</p>
      </div>
      <Landscape forecast={view.f} hour={view.hour} words={view.headline} onLook={(h) => (look = h)} />
    </section>

    <div class="soil">
      <div class="columns">
        <div class="col">
          {#if appState.notice}
            <div class="card compact soft row" role="status">
              <Icon name="check" size={20} stroke="2.2" />
              <span style="font-weight:600">{appState.notice}</span>
            </div>
          {/if}

          {#if followUp}
            <GrowIn vine={true}>
              <section class="card sage stack" style="--gap:12px" aria-labelledby="follow-title">
                <h2 class="title" id="follow-title">{LoopText.question(followUp.choice)}</h2>
                <div class="wrap">
                  {#each FollowUps.answersFor(followUp.choice) as answer}
                    <button
                      type="button"
                      class="pill"
                      disabled={busy}
                      onclick={() => run(() => appState.followUp(followUp, answer))}
                    >
                      {LoopText.answer(answer)}
                    </button>
                  {/each}
                  <button
                    type="button"
                    class="btn btn-plain muted"
                    disabled={busy}
                    onclick={() => run(() => appState.followUp(followUp, 'Passed'))}
                  >
                    Skip
                  </button>
                </div>
              </section>
            </GrowIn>
          {:else if wentWell}
            <GrowIn vine={true}>
              <section class="card sage stack" style="--gap:12px" aria-labelledby="helped-title">
                <h2 class="title" id="helped-title">{HelpText.question(wentWell.choice)}</h2>
                <div class="wrap">
                  {#each wentWell.own ?? [] as own}
                    <button
                      type="button"
                      class="pill"
                      disabled={busy}
                      onclick={() => run(() => appState.helped(wentWell, { own }))}
                    >
                      {own}
                    </button>
                  {/each}
                  {#each Helping.answersFor(wentWell.choice) as help}
                    <button
                      type="button"
                      class="pill"
                      disabled={busy}
                      onclick={() => run(() => appState.helped(wentWell, { help }))}
                    >
                      {HelpText.of(help)}
                    </button>
                  {/each}
                  <button
                    type="button"
                    class="btn btn-plain muted"
                    disabled={busy}
                    onclick={() => run(() => appState.helped(wentWell, null))}
                  >
                    Skip
                  </button>
                </div>
                <p class="small">{HelpText.optional}</p>
              </section>
            </GrowIn>
          {:else if appState.checkoutBody}
            <GrowIn vine={true}><FullnessAsk moment="EndOfDay" /></GrowIn>
          {:else if appState.asks?.checkout}
            <GrowIn vine={true}><CheckoutAsk ask={appState.asks.checkout} /></GrowIn>
          {:else if glpMode && (glpMode.askComfort || glpMode.askChange || appState.comfortGiven !== null)}
            <GrowIn vine={true}><GlpAsk glp={glpMode} /></GrowIn>
          {:else if appState.needsSleepTap}
            <GrowIn vine={true}>
              <section class="card sage stack" style="--gap:12px" aria-labelledby="sleep-title">
                <h2 class="title" id="sleep-title">How did you sleep?</h2>
                <div class="wrap">
                  {#each SleepText.answers as answer}
                    <button
                      type="button"
                      class="pill"
                      disabled={busy}
                      onclick={() => run(() => appState.setSleep(answer))}
                    >
                      {SleepText.of(answer)}
                    </button>
                  {/each}
                </div>
              </section>
            </GrowIn>
          {/if}

          {#if appState.asks?.vesta}
            <VestaCard vesta={appState.asks.vesta} />
          {/if}
        </div>

        <div class="col">
          <GrowIn vine={true}>
            <section class="card soft explore" aria-labelledby="explore-title">
              <h2 class="caps" id="explore-title">{TodayText.explore}</h2>
              {#if view.cardLine}
                <Fold title={view.cardLine}>
                  {#if view.card.next}
                    <p class="body">{view.card.when}</p>
                    {#if view.card.ideas.length > 0}
                      <ul class="ideas body">
                        {#each view.card.ideas as idea}
                          <li>{idea}</li>
                        {/each}
                      </ul>
                    {/if}
                    <p style="font-weight:600">{Notes.hunger}</p>
                  {/if}
                  {#if view.card.later}
                    <p class="small muted">{view.card.later}</p>
                  {/if}
                  {#if view.fromQuiz}
                    <p class="small muted">{TodayText.fromQuiz}</p>
                  {/if}
                  {#if view.card.ideas.length > 0}
                    <a class="btn btn-plain" style="align-self:flex-start;padding-left:0" href="go-tos"
                      >{GoToText.addYours}</a
                    >
                  {/if}
                </Fold>
              {/if}
              {#if glpMode}
                <Fold title={GlpText.heading(glpMode.stage)}>
                  <p class="body">One idea for today: {GlpText.todaysIdea(glpMode.stage, now)}.</p>
                  {#if glpMode.relearning}
                    <p class="small body">{GlpText.forecast(glpMode.stage)}</p>
                  {/if}
                  <a class="btn btn-plain" style="align-self:flex-start;padding-left:0" href="glp-1"
                    >More, and when to call someone</a
                  >
                </Fold>
              {/if}
              <TipCard />
              {#if appState.asks !== null && !appState.checkoutBody}
                <FullnessAsk />
              {/if}
              <GlpOffer />
              <NotificationsCard />
            </section>
          </GrowIn>
        </div>
      </div>
      <p class="aside"><a href="support">Eating feels harder lately? Find support</a></p>
      <p class="aside small" style="margin-top:0">General patterns, not medical advice.</p>
    </div>
  </div>
{/if}
