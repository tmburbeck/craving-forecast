<script lang="ts">
  import { Brand } from '../components/shared';
  import { api } from '../lib/api';
  import { router, setTitle } from '../lib/router.svelte';

  setTitle('Choose a new password · Salus');

  const email = $derived(router.searchParams.get('email') ?? '');
  const code = $derived(router.searchParams.get('code') ?? '');

  let password = $state('');
  let error = $state<string | null>(null);
  let busy = $state(false);
  let done = $state(false);
  let expired = $state(false);

  async function save(e: SubmitEvent) {
    e.preventDefault();
    if (busy) return;
    if (password.length < 10) {
      error = 'Use at least 10 characters.';
      return;
    }
    busy = true;
    error = null;
    try {
      error = await api.resetPassword(email, code, password);
      expired = error?.includes('expired') === true;
      if (error === null) {
        done = true;
        password = '';
      }
    } catch {
      error = "Couldn't reach Salus. Check your connection and try again.";
    } finally {
      busy = false;
    }
  }
</script>

<div class="narrow stack" style="--gap:22px">
  <Brand />
  {#if !email || !code}
    <div class="stack" style="--gap:8px">
      <h1 class="heading">This link isn't complete</h1>
      <p class="body">Open the link from your email again, or ask for a new one.</p>
    </div>
    <a class="btn btn-primary" href="/forgot">Get a new link</a>
  {:else if done}
    <div class="stack" style="--gap:8px" role="status">
      <h1 class="heading">Password changed</h1>
      <p class="body">Sign in with your new password.</p>
    </div>
    <a class="btn btn-primary" href="/signin">Sign in</a>
  {:else}
    <div class="stack" style="--gap:8px">
      <h1 class="heading">Choose a new password</h1>
      <p class="body">For <b>{email}</b>.</p>
    </div>
    <form class="stack" style="--gap:18px" onsubmit={save} novalidate>
      <input type="email" autocomplete="username" value={email} hidden readonly aria-hidden="true" />
      <div class="field">
        <label for="password">New password</label>
        <input
          id="password"
          type="password"
          autocomplete="new-password"
          bind:value={password}
          placeholder="At least 10 characters"
          required
          minlength={10}
          aria-describedby="password-hint"
        />
        <span id="password-hint" class="tiny muted"
          >At least 10 characters. A short phrase is easy to remember.</span
        >
      </div>
      {#if error !== null}
        <p class="error" role="alert">{error}</p>
      {/if}
      <button class="btn btn-primary" type="submit" disabled={busy}>
        {busy ? 'Saving…' : 'Save new password'}
      </button>
    </form>
    {#if expired}
      <a class="btn btn-plain" href="/forgot">Get a new link</a>
    {/if}
  {/if}
</div>
