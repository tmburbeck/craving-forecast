<script lang="ts">
  import { onMount } from 'svelte';
  import QuizOptions from '../components/QuizOptions.svelte';
  import { Icon } from '../components/shared';
  import { api, SignedOutError } from '../lib/api';
  import {
    AnswersText,
    OnboardingQuiz,
    type QuizAnswerValue,
    type QuizOption,
    type QuizQuestion,
  } from '../lib/presentation';
  import { navigate, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import type { OnboardingRequest, Trigger } from '../lib/types';

  setTitle(`${AnswersText.title} · Salus`);

  let saved = $state<OnboardingRequest | null>(null);
  let answers = $state<Record<string, QuizAnswerValue>>({});
  let triggers = $state<Set<Trigger>>(new Set());
  let open = $state<string | null>(null);
  let error = $state<string | null>(null);
  let busy = $state(false);

  const sameHour = $derived(saved !== null && answers.wake === answers.bed);

  const changed = $derived.by(() => {
    if (!saved) return false;
    const orig = OnboardingQuiz.read(saved);
    if (triggers.size !== orig.triggers.size) return true;
    for (const t of orig.triggers) {
      if (!triggers.has(t)) return true;
    }
    for (const [key, val] of Object.entries(orig.answers)) {
      if (answers[key] !== val) return true;
    }
    return false;
  });

  async function load() {
    error = null;
    try {
      const aboutMe = await api.getAboutMe();
      saved = aboutMe.answers;
      const parsed = OnboardingQuiz.read(aboutMe.answers);
      answers = parsed.answers;
      triggers = parsed.triggers;
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
        return;
      }
      error = "Couldn't get your answers. Check your connection and try again.";
    }
  }

  onMount(() => {
    void load();
  });

  function pick(q: QuizQuestion, o: QuizOption) {
    if (q.multi) {
      const t = o.value as Trigger;
      const next = new Set(triggers);
      if (!next.delete(t)) next.add(t);
      triggers = next;
      return;
    }
    answers = { ...answers, [q.key]: o.value };
    open = null;
  }

  async function save() {
    if (busy || !saved) return;
    busy = true;
    error = null;
    try {
      await appState.saveAnswers(
        OnboardingQuiz.buildRequest(answers, triggers, saved.timeZoneId ?? '')
      );
      navigate('/today');
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
        return;
      }
      error = "Couldn't save your answers. Check your connection and try again.";
    } finally {
      busy = false;
    }
  }
</script>

<div class="wide close stack" style="--gap:20px">
  <div class="stack" style="--gap:8px">
    <h1 class="heading">{AnswersText.title}</h1>
    <p class="body">{AnswersText.lead}</p>
  </div>
  {#if saved !== null}
    <div class="card answers">
      {#each OnboardingQuiz.questions as q (q.key)}
        <div class="answer-row">
          <button
            type="button"
            class="answer-head"
            aria-expanded={open === q.key ? 'true' : 'false'}
            disabled={busy}
            onclick={() => (open = open === q.key ? null : q.key)}
          >
            <span class="grow"
              ><span class="small muted">{AnswersText.short(q.key)}</span><span class="said"
                >{OnboardingQuiz.say(q, answers, triggers) || AnswersText.pickOne}</span
              ></span
            >
            <span class="chev" aria-hidden="true"><Icon name="back" size={16} stroke="2.2" /></span>
          </button>
          {#if open === q.key}
            <div class="stack" style="--gap:12px;padding-bottom:18px">
              <p style="font-weight:600">{q.text}</p>
              <QuizOptions
                question={q}
                {answers}
                {triggers}
                disabled={busy}
                onPick={(o) => pick(q, o)}
              />
            </div>
          {/if}
        </div>
      {/each}
    </div>
    {#if sameHour}
      <p class="error" role="alert">{AnswersText.sameHour}</p>
    {/if}
    {#if error !== null}
      <p class="error" role="alert">{error}</p>
    {/if}
    <button
      type="button"
      class="btn btn-primary"
      disabled={busy || !changed || sameHour || triggers.size === 0}
      onclick={save}
    >
      {busy ? 'Saving…' : AnswersText.save}
    </button>
    <p class="small muted center">
      Times are in {AnswersText.place(saved.timeZoneId ?? '')}. When you travel, Salus follows your
      device.
    </p>
  {:else if error !== null}
    <p class="error" role="alert">{error}</p>
    <button type="button" class="btn btn-primary" onclick={load}>Try again</button>
  {:else}
    <p class="body" role="status">Getting your answers…</p>
  {/if}
  <a class="btn btn-plain" style="align-self:center" href="/insights">Back to Insights</a>
</div>
