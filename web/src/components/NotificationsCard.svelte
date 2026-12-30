<script lang="ts">
  import { onMount } from 'svelte';
  import { ChoicesText, TodayText } from '../lib/presentation';
  import { push, type PushStatus } from '../lib/push';
  import { appState } from '../lib/state.svelte';
  import { Fold } from './shared';

  interface Props {
    /** False: the dismissible offer on Today. True: the settings section on Insights. */
    settings?: boolean;
  }

  let { settings = false }: Props = $props();

  const DISMISS_KEY = 'salus.notifyPromptDismissed';
  const UNSUPPORTED: PushStatus = {
    supported: false,
    ios: false,
    installed: false,
    permission: 'unsupported',
    subscribed: false,
    needsHomeScreen: false,
    blocked: false,
    canAsk: false,
  };

  let status = $state<PushStatus | null>(null);
  let dismissed = $state(false);
  let busy = $state(false);
  let message = $state<string | null>(null);

  onMount(async () => {
    try {
      const s = await push.status();
      status = s;
      if (!settings) {
        try {
          dismissed = localStorage.getItem(DISMISS_KEY) !== null;
        } catch {
          dismissed = false;
        }
      }
      if (s.canAsk) await push.prepare();
    } catch {
      status = UNSUPPORTED;
    }
  });

  function describe(s: PushStatus): string {
    if (s.subscribed) {
      return `On for this device. ${ChoicesText.expect(appState.asks?.notifications, new Date())}`;
    }
    if (s.needsHomeScreen) {
      return 'On iPhone and iPad, add Salus to your Home Screen (Share, then Add to Home Screen) and open it from there to turn notifications on.';
    }
    if (s.blocked) {
      return "Blocked for this site in your browser's settings. Allow notifications for Salus there, then come back.";
    }
    if (!s.supported) {
      return "This browser can't show notifications.";
    }
    return 'Off on this device.';
  }

  async function run(action: () => Promise<void>) {
    if (busy) return;
    busy = true;
    try {
      await action();
      status = await push.status();
    } catch {
      message = "That didn't work. Check your connection and try again.";
    } finally {
      busy = false;
    }
  }

  function enable() {
    return run(async () => {
      const on = await push.enable();
      message = on ? 'Notifications are on. Send a test any time from Insights.' : null;
      if (!on) status = await push.status();
    });
  }

  function disable() {
    return run(async () => {
      await push.disable();
      message = 'Notifications are off for this device.';
    });
  }

  function test() {
    return run(async () => {
      const sent = await push.sendTest();
      message =
        sent > 0
          ? 'Test sent. It should arrive in a few seconds.'
          : 'Nothing was sent. Try turning notifications off and on again.';
    });
  }

  function dismiss() {
    dismissed = true;
    try {
      localStorage.setItem(DISMISS_KEY, '1');
    } catch {
      // storage blocked
    }
  }
</script>

<!-- Prompt = the one-time offer on Today. Settings = the always-there section on Insights. -->
{#if status}
  {#if !settings}
    {#if !dismissed && (status.canAsk || status.needsHomeScreen)}
      <Fold title={TodayText.headsUps}>
        {#if status.needsHomeScreen}
          <p class="body">
            On iPhone and iPad, add Salus to your Home Screen first: tap <b>Share</b>, then
            <b>Add to Home Screen</b>, and open Salus from there.
          </p>
        {:else}
          <p class="body">{TodayText.headsUpsBody}</p>
        {/if}
        {#if message !== null}
          <p class="small" role="status" style="font-weight:600;color:var(--link)">{message}</p>
        {/if}
        <div class="wrap">
          {#if status.canAsk}
            <button
              type="button"
              class="btn btn-primary"
              style="width:auto;min-height:48px;font-size:16px"
              disabled={busy}
              onclick={enable}>Turn on notifications</button
            >
          {/if}
          <button type="button" class="btn btn-plain muted" onclick={dismiss}>Not now</button>
        </div>
      </Fold>
    {/if}
  {:else}
    <section class="stack" style="--gap:10px" aria-labelledby="notify-settings">
      <h2 class="caps" id="notify-settings">Notifications</h2>
      <div class="card compact stack" style="--gap:10px">
        <p>{describe(status)}</p>
        {#if message !== null}
          <p class="small" role="status" style="font-weight:600;color:var(--link)">{message}</p>
        {/if}
        <div class="wrap">
          {#if status.subscribed}
            <button type="button" class="pill" disabled={busy} onclick={test}>Send a test</button>
            <button type="button" class="pill" disabled={busy} onclick={disable}>Turn off</button>
          {:else if status.canAsk}
            <button type="button" class="pill" aria-pressed="false" disabled={busy} onclick={enable}
              >Turn on notifications</button
            >
          {/if}
        </div>
      </div>
    </section>
  {/if}
{/if}
