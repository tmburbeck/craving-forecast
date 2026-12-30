<script lang="ts">
  import { onMount } from 'svelte';
  import QuizOptions from '../components/QuizOptions.svelte';
  import { Icon } from '../components/shared';
  import { api, SignedOutError } from '../lib/api';
  import {
    localTimeZoneId,
    OnboardingQuiz,
    type QuizAnswerValue,
    type QuizOption,
    type QuizQuestion,
  } from '../lib/presentation';
  import { navigate, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import type { Trigger } from '../lib/types';

  setTitle('Quick quiz · Salus');

  const questions = OnboardingQuiz.questions;

  let answers = $state<Record<string, QuizAnswerValue>>({});
  let triggers = $state<Set<Trigger>>(new Set());
  let step = $state(0);
  let busy = $state(false);
  let ready = $state(false);
  let error = $state<string | null>(null);

  const q = $derived(questions[step]);
  const last = $derived(step === questions.length - 1);
  const answered = $derived(
    q.multi ? triggers.size > 0 : Object.prototype.hasOwnProperty.call(answers, q.key)
  );

  onMount(async () => {
    try {
      const me = appState.me ?? (await appState.refreshMe());
      if (me === null) {
        navigate('/signin', { replace: true, noTransition: true });
        return;
      }
      if (me.hasProfile) {
        navigate('/today', { replace: true, noTransition: true });
        return;
      }
      ready = true;
    } catch {
      // it says what's wrong, offers to try again, and leads back here
      navigate('/today', { replace: true, noTransition: true });
    }
  });

  function pick(question: QuizQuestion, opt: QuizOption) {
    if (question.multi) {
      const t = opt.value as Trigger;
      const next = new Set(triggers);
      if (!next.delete(t)) next.add(t);
      triggers = next;
      return;
    }
    const nextAnswers: Record<string, QuizAnswerValue> = { ...answers, [question.key]: opt.value };
    // the same hour can't be both
    if (question.key === 'wake' && nextAnswers.bed === opt.value) {
      delete nextAnswers.bed;
    }
    answers = nextAnswers;
    if (step < questions.length - 1) step++;
  }

  async function next() {
    if (step < questions.length - 1) {
      step++;
      return;
    }
    busy = true;
    error = null;
    try {
      const res = await api.createProfile(
        OnboardingQuiz.buildRequest(answers, triggers, localTimeZoneId())
      );
      appState.seed({ email: appState.me?.email ?? '', hasProfile: true }, res.forecast);
      await appState.load();
      navigate('/today');
    } catch (e) {
      if (e instanceof SignedOutError) {
        navigate('/signin');
        return;
      }
      error = "Couldn't save your answers. Check your connection and try again.";
    } finally {
      busy = false;
    }
  }
</script>

{#if ready}
  <div class="narrow stack" style="--gap:18px">
    <div class="row" style="--gap:12px">
      {#if step > 0}
        <button type="button" class="btn icon-btn" aria-label="Back" onclick={() => step--}>
          <Icon name="back" size={18} stroke="2.2" />
        </button>
      {:else}
        <span style="width:44px;flex:none"></span>
      {/if}
      <div
        class="segments"
        role="progressbar"
        aria-valuemin={1}
        aria-valuemax={questions.length}
        aria-valuenow={step + 1}
        aria-label="Quiz progress"
      >
        {#each questions as _, i (i)}
          <span class={i < step ? 'done' : i === step ? 'on' : ''}></span>
        {/each}
      </div>
    </div>
    <span class="small muted" style="font-weight:600"
      >Question {step + 1} of {questions.length} · about a minute</span
    >

    <div class="fill stack" style="--gap:18px">
      {#if step === 0}
        <p class="body">
          Nine quick taps give Salus a starting pattern, so your forecast works from today.
        </p>
      {/if}
      <h1 class="heading">{q.text}</h1>
      {#if q.multi}
        <span class="small muted" style="font-weight:600">Pick all that apply</span>
      {/if}
      {#key q.key}
        <QuizOptions
          question={q}
          {answers}
          {triggers}
          disabled={busy}
          onPick={(o) => pick(q, o)}
        />
      {/key}
    </div>

    {#if error !== null}
      <p class="error" role="alert">{error}</p>
    {/if}
    <button type="button" class="btn btn-primary" disabled={!answered || busy} onclick={next}>
      {last ? (busy ? 'Building your forecast…' : 'See my forecast') : 'Next'}
    </button>
  </div>
{/if}
