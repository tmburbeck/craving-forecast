<script lang="ts">
  import { api } from '../lib/api';
  import { setTitle } from '../lib/router.svelte';
  import { Brand } from '../components/shared';

  setTitle('Contact Salus');

  let email = $state('');
  let message = $state('');
  let website = $state('');
  let error = $state<string | null>(null);
  let busy = $state(false);
  let sent = $state(false);

  async function send(e: SubmitEvent) {
    e.preventDefault();
    if (busy) return;
    if (!email.includes('@')) {
      error = "Enter the email address you'd like a reply at.";
      return;
    }
    if (message.trim().length < 10) {
      error = 'Write a little more so we can help.';
      return;
    }
    busy = true;
    error = null;
    try {
      error = await api.sendContact(email.trim(), message.trim(), website || null);
      sent = error === null;
    } catch {
      error = "Couldn't reach Salus. Check your connection and try again.";
    } finally {
      busy = false;
    }
  }
</script>

<div class="narrow stack" style="--gap:22px">
  <div class="row between">
    <Brand />
    <a class="btn btn-plain" href="/">Back to Salus</a>
  </div>
  {#if !sent}
    <div class="stack" style="--gap:8px">
      <h1 class="heading">Contact Salus</h1>
      <p class="body">
        Questions, problems, or a request about your data, like a copy or a correction. You'll get a reply by email.
      </p>
    </div>
    <form class="stack" style="--gap:18px" onsubmit={send} novalidate>
      <div class="field">
        <label for="email">Your email</label>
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
        <label for="message">Message</label>
        <textarea id="message" rows="6" maxlength="4000" bind:value={message} required></textarea>
      </div>
      <!-- Hidden from people; bots fill it in, and the server quietly drops those messages. -->
      <div class="hp" aria-hidden="true">
        <label for="website">Website</label>
        <input id="website" type="text" tabindex="-1" autocomplete="off" bind:value={website} />
      </div>
      {#if error !== null}
        <p class="error" role="alert">{error}</p>
      {/if}
      <button class="btn btn-primary" type="submit" disabled={busy}
        >{busy ? 'Sending…' : 'Send message'}</button
      >
    </form>
    <p class="small muted">
      Your message and email go only to the person who runs Salus, to answer you. See the
      <a href="/privacy">privacy policy</a>.
    </p>
  {:else}
    <div class="stack" style="--gap:8px" role="status">
      <h1 class="heading">Message sent</h1>
      <p class="body">
        Thanks for writing. You'll get a reply at <b>{email.trim()}</b>, usually within a few days.
      </p>
    </div>
    <a class="btn btn-primary" href="/">Back to Salus</a>
  {/if}
</div>
