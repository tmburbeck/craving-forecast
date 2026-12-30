<script lang="ts">
  import { Brand } from '../components/shared';
  import { api } from '../lib/api';
  import { push } from '../lib/push';
  import { navigate, router, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';

  const signingIn = $derived(router.currentPath.toLowerCase().includes('/signin'));

  let email = $state('');
  let password = $state('');
  let isAdult = $state(false);
  let error = $state<string | null>(null);
  let busy = $state(false);

  $effect(() => {
    setTitle(`${signingIn ? 'Sign in' : 'Create account'} · Salus`);
  });

  function switchMode() {
    error = null;
    navigate(signingIn ? '/signup' : '/signin', { replace: true });
  }

  async function submit(e: SubmitEvent) {
    e.preventDefault();
    if (busy) return;
    const trimmedEmail = email.trim();
    if (!trimmedEmail.includes('@')) {
      error = 'Enter your email address.';
      return;
    }
    if (password.length === 0) {
      error = 'Enter your password.';
      return;
    }
    if (!signingIn && !isAdult) {
      error = "Salus is for adults. Tick the box to confirm you're 18 or older.";
      return;
    }

    busy = true;
    error = null;
    try {
      error = signingIn
        ? await api.signIn(trimmedEmail, password)
        : await api.register(trimmedEmail, password);
      if (error !== null) return;
      password = '';
      appState.reset();
      await push.reattach();
      const me = await appState.refreshMe();
      navigate(me?.hasProfile ? '/today' : '/quiz');
    } catch {
      error = "Couldn't reach Salus. Check your connection and try again.";
    } finally {
      busy = false;
    }
  }
</script>

<div class="narrow stack" style="--gap:22px">
  <Brand />
  <div class="stack" style="--gap:8px">
    <h1 class="heading">{signingIn ? 'Welcome back' : 'Create your account'}</h1>
    <p class="body">
      {signingIn
        ? 'Sign in to pick up your forecast where you left off.'
        : "Next is a one-minute quiz, and there's no food diary to keep. Your forecast is saved to your account, so it's there on your phone, iPad and computer."}
    </p>
  </div>

  <form class="stack" style="--gap:18px" onsubmit={submit} novalidate>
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
    <div class="field">
      <label for="password">Password</label>
      <input
        id="password"
        type="password"
        autocomplete={signingIn ? 'current-password' : 'new-password'}
        bind:value={password}
        placeholder={signingIn ? 'Your password' : 'At least 10 characters'}
        required
        minlength={10}
        aria-describedby={signingIn ? undefined : 'password-hint'}
      />
      {#if !signingIn}
        <span id="password-hint" class="tiny muted"
          >At least 10 characters. A short phrase is easy to remember.</span
        >
      {/if}
    </div>
    {#if !signingIn}
      <label class="check"
        ><input type="checkbox" bind:checked={isAdult} onchange={() => (error = null)} /> I'm 18 or older</label
      >
    {/if}
    {#if error !== null}
      <p class="error" role="alert">{error}</p>
    {/if}
    <button class="btn btn-primary" type="submit" disabled={busy}>
      {busy
        ? signingIn
          ? 'Signing in…'
          : 'Creating your account…'
        : signingIn
          ? 'Sign in'
          : 'Create account'}
    </button>
  </form>

  {#if signingIn}
    <a class="btn btn-plain" href="/forgot" style="margin-top:-12px">Forgot your password?</a>
  {/if}
  <a class="btn btn-plain muted" href="/help" style="margin-top:-12px">Help & FAQ</a>
  <a class="btn btn-plain muted small" href="/privacy" style="margin-top:-20px">Privacy policy</a>
  <a class="btn btn-plain muted small" href="/support" style="margin-top:-20px">Find support</a>
  <button class="btn btn-plain" type="button" onclick={switchMode}>
    {signingIn ? 'New here? Create an account' : 'Already have an account? Sign in'}
  </button>
</div>
