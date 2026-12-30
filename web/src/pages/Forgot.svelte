<script lang="ts">
  import { Brand } from '../components/shared';
  import { api } from '../lib/api';
  import { setTitle } from '../lib/router.svelte';

  setTitle('Forgot your password · Salus');

  let email = $state('');
  let error = $state<string | null>(null);
  let busy = $state(false);
  let sent = $state(false);

  async function send(e: SubmitEvent) {
    e.preventDefault();
    if (busy) return;
    if (!email.includes('@')) {
      error = 'Enter your email address.';
      return;
    }
    busy = true;
    error = null;
    try {
      error = await api.requestPasswordReset(email.trim());
      sent = error === null;
    } catch {
      error = "Couldn't reach Salus. Check your connection and try again.";
    } finally {
      busy = false;
    }
  }
</script>

<div class="narrow stack" style="--gap:22px">
  <Brand />
  {#if !sent}
    <div class="stack" style="--gap:8px">
      <h1 class="heading">Forgot your password?</h1>
      <p class="body">
        Enter the email you signed up with and Salus will send a link to choose a new one.
      </p>
    </div>
    <form class="stack" style="--gap:18px" onsubmit={send} novalidate>
      <div class="field">
        <label for="email">Email</label>
        <input
          id="email"
          type="email"
          autocomplete="email"
          inputmode="email"
          bind:value={email}
          placeholder="you@example.com"
          required
        />
      </div>
      {#if error !== null}
        <p class="error" role="alert">{error}</p>
      {/if}
      <button class="btn btn-primary" type="submit" disabled={busy}>
        {busy ? 'Sending…' : 'Send reset link'}
      </button>
    </form>
  {:else}
    <div class="stack" style="--gap:8px" role="status">
      <h1 class="heading">Check your email</h1>
      <p class="body">
        If <b>{email.trim()}</b> has a Salus account, a link to choose a new password is on its way. It
        works once, for the next hour.
      </p>
      <p class="small muted">
        Nothing after a few minutes? Check your junk or spam folder, or try again.
      </p>
    </div>
    <button class="btn btn-plain" type="button" onclick={() => (sent = false)}>Send it again</button>
  {/if}
  <a class="btn btn-plain" href="/signin">Back to sign in</a>
</div>
