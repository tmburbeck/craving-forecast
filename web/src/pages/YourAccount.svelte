<script lang="ts">
  import { onMount } from 'svelte';
  import { Brand } from '../components/shared';
  import { api, SignedOutError } from '../lib/api';
  import { AccountText } from '../lib/presentation';
  import { navigate, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';

  setTitle(`${AccountText.title} · Salus`);

  const UNREACHABLE = "Couldn't reach Salus. Check your connection and try again.";

  let email = $state<string | null>(null);
  let current = $state('');
  let nextPassword = $state('');
  let error = $state<string | null>(null);
  let busy = $state(false);
  let saved = $state(false);
  let offline = $state(false);

  function signedOut() {
    appState.reset();
    navigate('/signin');
  }

  async function load() {
    offline = false;
    try {
      const me = await api.getMe();
      if (me) email = me.email;
      else signedOut();
    } catch {
      offline = true;
    }
  }

  onMount(() => {
    void load();
  });

  async function save(e: SubmitEvent) {
    e.preventDefault();
    if (busy) return;
    saved = false;
    error =
      current.length === 0
        ? AccountText.needCurrent
        : nextPassword.length < AccountText.shortest
          ? AccountText.tooShort
          : null;
    if (error !== null) return;
    busy = true;
    try {
      error = await api.changePassword(current, nextPassword);
      if (error === null) {
        saved = true;
        current = '';
        nextPassword = '';
      }
    } catch (e) {
      if (e instanceof SignedOutError) {
        signedOut();
        return;
      }
      error = UNREACHABLE;
    } finally {
      busy = false;
    }
  }
</script>

<div class="narrow stack" style="--gap:28px">
  <div class="stack" style="--gap:14px">
    <Brand />
    <h1 class="heading">{AccountText.title}</h1>
    {#if email !== null}
      <p class="body">Signed in as <b>{email}</b>.</p>
    {/if}
  </div>
  {#if email !== null}
    <section class="card stack" style="--gap:12px" aria-labelledby="data-title">
      <h2 class="title" id="data-title">{AccountText.dataTitle}</h2>
      <p class="body">{AccountText.dataLead}</p>
      <p class="small muted">{AccountText.dataCare}</p>
      <a class="btn btn-primary" href="/api/me/export" download>{AccountText.download}</a>
    </section>

    <section class="card stack" style="--gap:14px" aria-labelledby="password-title">
      <h2 class="title" id="password-title">{AccountText.passwordTitle}</h2>
      <p class="body">{AccountText.passwordLead}</p>
      <form class="stack" style="--gap:18px" onsubmit={save} novalidate>
        <input
          type="email"
          autocomplete="username"
          value={email}
          hidden
          readonly
          aria-hidden="true"
        />
        <div class="field">
          <label for="current">{AccountText.current}</label>
          <input
            id="current"
            type="password"
            autocomplete="current-password"
            bind:value={current}
            required
          />
        </div>
        <div class="field">
          <label for="new">{AccountText.newPassword}</label>
          <input
            id="new"
            type="password"
            autocomplete="new-password"
            bind:value={nextPassword}
            required
            minlength={AccountText.shortest}
            aria-describedby="new-hint"
          />
          <span id="new-hint" class="tiny muted">{AccountText.hint}</span>
        </div>
        {#if error !== null}
          <p class="error" role="alert">{error}</p>
        {/if}
        {#if saved}
          <p style="font-weight:600" role="status">{AccountText.saved}</p>
        {/if}
        <button class="btn btn-primary" type="submit" disabled={busy}>
          {busy ? 'Saving…' : AccountText.save}
        </button>
      </form>
    </section>
  {:else if offline}
    <p class="error" role="alert">{UNREACHABLE}</p>
    <button type="button" class="btn btn-primary" onclick={load}>Try again</button>
  {/if}
  <a class="btn btn-plain" href="/insights">Back to Insights</a>
</div>
