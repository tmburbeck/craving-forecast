<script lang="ts">
  import { Brand } from '../components/shared';
  import { api, SignedOutError } from '../lib/api';
  import { push } from '../lib/push';
  import { navigate, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';

  setTitle('Delete your account · Salus');

  let password = $state('');
  let error = $state<string | null>(null);
  let busy = $state(false);
  let deleted = $state(false);

  async function deleteAccount(e: SubmitEvent) {
    e.preventDefault();
    if (busy) return;
    if (password.length === 0) {
      error = 'Enter your password.';
      return;
    }
    busy = true;
    error = null;
    try {
      // Unsubscribe this browser first, while still signed in.
      try {
        await push.disable();
      } catch {
        // continue even if push is unavailable
      }
      error = await api.deleteAccount(password);
      if (error === null) {
        appState.reset();
        deleted = true;
      }
    } catch (e) {
      if (e instanceof SignedOutError) {
        navigate('/signin');
        return;
      }
      error = "Couldn't reach Salus. Check your connection and try again.";
    } finally {
      busy = false;
    }
  }
</script>

<div class="narrow stack" style="--gap:22px">
  <Brand />
  {#if !deleted}
    <div class="stack" style="--gap:8px">
      <h1 class="heading">Delete your account?</h1>
      <p class="body">This removes your account and everything Salus keeps with it, for good:</p>
      <ul class="body delete-list">
        <li>your sign-in and email address</li>
        <li>your quiz answers, go-tos, check-ins and evening checkouts</li>
        <li>what Salus has learned about your craving windows</li>
        <li>your hunger answers and anything kept by GLP-1 mode</li>
        <li>notifications on every device</li>
      </ul>
      <p class="body">
        It can't be undone. You can sign up again later, but you'd start from day one.
      </p>
    </div>
    <form class="stack" style="--gap:18px" onsubmit={deleteAccount} novalidate>
      <div class="field">
        <label for="password">Enter your password to confirm</label>
        <input
          id="password"
          type="password"
          autocomplete="current-password"
          bind:value={password}
          required
        />
      </div>
      {#if error !== null}
        <p class="error" role="alert">{error}</p>
      {/if}
      <button class="btn btn-primary btn-delete" type="submit" disabled={busy}>
        {busy ? 'Deleting…' : 'Delete my account'}
      </button>
    </form>
    <a class="btn btn-plain" href="/insights">Keep my account</a>
  {:else}
    <div class="stack" style="--gap:8px" role="status">
      <h1 class="heading">Your account is deleted</h1>
      <p class="body">
        Everything Salus kept about you is gone. Thank you for giving it a try, and take good care
        of yourself.
      </p>
    </div>
    <a class="btn btn-primary" href="/">Back to the start</a>
  {/if}
</div>
