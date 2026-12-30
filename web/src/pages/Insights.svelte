<script lang="ts">
  import { api } from '../lib/api';
  import { AccountText, AnswersText, GlpText, GoToText, Noticing } from '../lib/presentation';
  import { push } from '../lib/push';
  import { navigate, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import HelpingCard from '../components/HelpingCard.svelte';
  import KeptAnswers from '../components/KeptAnswers.svelte';
  import LookCard from '../components/LookCard.svelte';
  import NotificationChoicesCard from '../components/NotificationChoicesCard.svelte';
  import NotificationsCard from '../components/NotificationsCard.svelte';
  import PatternHills from '../components/PatternHills.svelte';
  import WeeklyCard from '../components/WeeklyCard.svelte';
  import { GrowIn, Icon } from '../components/shared';

  setTitle('Insights · Salus');

  let signingOut = $state(false);
  let signOutFailed = $state(false);

  const forecast = $derived(appState.forecast);
  const noticing = $derived(forecast ? Noticing.from(forecast) : null);

  async function signOut() {
    if (signingOut) return;
    signingOut = true;
    signOutFailed = false;
    try {
      // Stop this device getting the old account's nudges.
      try {
        await push.disable();
      } catch {
        // ignore push unsubscribe failure when signing out
      }
      await api.signOut();
      appState.reset();
      navigate('/signin');
    } catch {
      signOutFailed = true;
    } finally {
      signingOut = false;
    }
  }
</script>

{#if forecast && noticing}
  <div class="wide stack" style="--gap:24px">
    <div class="stack" style="--gap:8px">
      <h1 class="heading">What Salus is noticing</h1>
      <p class="body">{noticing.summary}</p>
    </div>

    <div class="columns">
      <div class="col">
        <GrowIn vine={true}>
          <section class="card forest noticed" aria-labelledby="noticed-title">
            <div class="stack" style="--gap:8px">
              <h2 id="noticed-title">{noticing.main.title}</h2>
              <p>{noticing.main.detail}</p>
            </div>
            <PatternHills {forecast} />
            <p class="small">
              Not quite right? Check-ins and the evening checkout on Today both change what Salus notices.
            </p>
          </section>
        </GrowIn>

        <WeeklyCard />
        <HelpingCard />

        {#each noticing.more as x, i}
          <GrowIn vine={i === 0}>
            <section class="card {i % 2 === 0 ? 'sprig' : 'sage'} stack" style="--gap:6px">
              <h2 class="title">{x.title}</h2>
              <p class="body" style={i % 2 === 0 ? 'padding-right:48px' : undefined}>{x.detail}</p>
            </section>
          </GrowIn>
        {/each}
      </div>

      <div class="col">
        <section class="card soft stack" style="--gap:8px">
          <h2 class="title">What's shaping today</h2>
          {#if forecast.contextFactors.length === 0}
            <p class="body">
              {forecast.sleep == null
                ? 'Nothing yet. Answer "How did you sleep?" on Today to add something.'
                : 'Nothing unusual, so the forecast follows your usual days.'}
            </p>
          {:else}
            <ul class="ideas body">
              {#each forecast.contextFactors as x}
                <li>{x.label}</li>
              {/each}
            </ul>
          {/if}
        </section>

        {#if forecast.archetypes.length > 0}
          <section class="card stack" style="--gap:12px">
            <div class="stack" style="--gap:6px">
              <h2 class="title">Your quiz gave Salus a starting point</h2>
              <p class="body">These are common patterns, not things it has noticed about you.</p>
            </div>
            <ul class="ideas body" style="gap:10px">
              {#each forecast.archetypes as a}
                <li><b style="font-weight:600;color:var(--ink)">{a.name}.</b> {a.description}</li>
              {/each}
            </ul>
          </section>
        {/if}

        <section class="stack" style="--gap:10px" aria-labelledby="yours-title">
          <h2 class="caps" id="yours-title">Make it yours</h2>
          <LookCard />
          <div class="card compact stack" style="--gap:10px">
            <p><b style="font-weight:600">{AnswersText.title}.</b> {AnswersText.offer}</p>
            <div class="wrap"><a class="btn pill" href="/quiz-answers">Change my answers</a></div>
          </div>
          <div class="card compact stack" style="--gap:10px">
            <p><b style="font-weight:600">{GoToText.title}.</b> {GoToText.offer}</p>
            <div class="wrap"><a class="btn pill" href="/go-tos">See my go-tos</a></div>
          </div>
        </section>
        <NotificationsCard settings={true} />
        <NotificationChoicesCard />
        <KeptAnswers />
        <section class="stack" style="--gap:10px" aria-labelledby="glp-settings">
          <h2 class="caps" id="glp-settings">GLP-1 medicine</h2>
          <div class="card compact stack" style="--gap:10px">
            <p>{GlpText.setting(appState.asks?.glp?.stage)}</p>
            <div class="wrap">
              <a class="btn pill" href="/glp-1"
                >{appState.asks?.glp ? 'Change or turn off' : 'See how'}</a
              >
            </div>
          </div>
        </section>

        {#if appState.me?.email}
          <p class="small muted center">Signed in as {appState.me.email}</p>
        {/if}
        <a class="btn btn-plain" style="align-self:center" href="/help"
          ><Icon name="help" size={18} /> Help & FAQ</a
        >
        <a class="btn btn-plain" style="align-self:center;margin-top:-10px" href="/support"
          >Find support</a
        >
        <a class="btn btn-plain" style="align-self:center;margin-top:-10px" href="/your-account"
          >{AccountText.link}</a
        >
        <button
          type="button"
          class="btn btn-plain muted"
          style="align-self:center"
          disabled={signingOut}
          onclick={signOut}>Sign out</button
        >
        {#if signOutFailed}
          <p class="error center" role="alert">
            Couldn't sign you out. Check your connection and try again.
          </p>
        {/if}
        <a
          class="btn btn-plain muted small"
          style="align-self:center;margin-top:-10px"
          href="/delete-account">Delete my account</a
        >
        <a
          class="btn btn-plain muted small"
          style="align-self:center;margin-top:-14px"
          href="/privacy">Privacy policy</a
        >
      </div>
    </div>
  </div>
{/if}
