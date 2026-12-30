<script lang="ts">
  import { onDestroy, onMount, tick } from 'svelte';
  import { api, SignedOutError } from '../lib/api';
  import { Replies } from '../lib/presentation';
  import { navigate, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import { VESTA_REPLY_LONGEST, type VestaSaid } from '../lib/types';
  import {
    lightClass,
    rememberVestaTalk,
    VestaTalk,
    VestaText,
    type VestaLine,
  } from '../components/VestaCard.svelte';
  import VestaScene from '../components/VestaScene.svelte';
  import { Choices } from '../components/shared';

  setTitle('Vesta · Salus');

  let talk = $state<VestaTalk | null>(null);
  let log = $state<readonly VestaLine[]>([]);
  let now = $state<VestaSaid | null>(null);
  let canUndo = $state(false);
  let ended = $state(false);

  let writing = $state(false);
  let typing = $state(false);
  let sending = $state(false);
  let typed = $state('');
  let error = $state<string | null>(null);

  let scrollEl = $state<HTMLDivElement | undefined>();
  let logEl = $state<HTMLDivElement | undefined>();
  let boxEl = $state<HTMLInputElement | undefined>();

  let still = false;
  let alive = true;
  let runSeq = 0;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const visibleLog = $derived(writing ? log.slice(0, -1) : log);

  function syncTalk() {
    if (!talk) return;
    log = [...talk.log];
    now = talk.now;
    canUndo = talk.canUndo;
    ended = talk.ended;
  }

  async function load() {
    error = null;
    typing = false;
    try {
      const chat = await api.getVesta();
      if (!chat) {
        navigate('/today', { replace: true });
        return;
      }
      talk = new VestaTalk(chat);
      await say();
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
      } else {
        error = Replies.failed;
      }
    }
  }

  async function pick(i: number) {
    if (!talk || !now) return;
    const reply = now.replies[i];
    if (!reply) return;
    if (reply.next.length === 0) {
      typing = true;
      await tick();
      try {
        boxEl?.focus();
      } catch {
        // ignore focus errors
      }
      return;
    }
    talk.pick(reply);
    await say(true);
  }

  async function send(e: SubmitEvent) {
    e.preventDefault();
    if (!talk || sending || !typed.trim()) return;
    sending = true;
    error = null;
    const text = typed.trim();
    try {
      const answer = await api.tellVesta({ time: talk.time, text });
      talk.typed(text, answer);
      typing = false;
      typed = '';
    } catch (err) {
      if (err instanceof SignedOutError) {
        appState.reset();
        navigate('/signin');
        return;
      }
      error = VestaText.lost;
      return;
    } finally {
      sending = false;
    }
    await say(true);
  }

  /** Her line is there at once for anyone who asked for less motion. Otherwise a small flame burns while she writes. */
  async function say(moveFocus = false) {
    const current = talk;
    if (!current) return;
    const seq = ++runSeq;
    if (timer !== undefined) {
      clearTimeout(timer);
      timer = undefined;
    }
    syncTalk();
    if (moveFocus) {
      // The tapped button is gone, so the keyboard and screen readers go on from the chat.
      await tick();
      try {
        logEl?.focus({ preventScroll: true });
      } catch {
        // ignore focus errors
      }
    }
    if (!still) {
      writing = true;
      await tick();
      window.salusGarden?.toEnd(scrollEl ?? null);
      await new Promise<void>((resolve) => {
        timer = setTimeout(() => {
          timer = undefined;
          resolve();
        }, current.pause);
      });
      if (!alive || seq !== runSeq) return;
      writing = false;
    }
    await tick();
    window.salusGarden?.toEnd(scrollEl ?? null);
    if (current.ended) {
      rememberVestaTalk(current.time);
    }
  }

  async function undo() {
    if (!talk) return;
    talk.undo();
    typing = false;
    syncTalk();
    await tick();
    window.salusGarden?.toEnd(scrollEl ?? null);
  }

  onMount(() => {
    try {
      still = window.salusGarden?.still() ?? false;
    } catch {
      still = false;
    }
    void load();
  });

  onDestroy(() => {
    alive = false;
    if (timer !== undefined) {
      clearTimeout(timer);
      timer = undefined;
    }
  });
</script>

<!-- A chat with Vesta. Every line is written ahead of time and arrives with the first request, so taps stay on this device.
     Only a typed food goes to the server, which answers it and keeps nothing. -->
{#if talk && now}
  <div class="vesta {lightClass(VestaText.light(talk.time))}">
    <header class="vesta-top">
      <a class="vesta-back" href="/today" aria-label="Back to Today">
        <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true">
          <path d="M15 5l-7 7 7 7" />
        </svg>
      </a>
      <div>
        <h1>{VestaText.name}</h1>
        <p>{VestaText.of(talk.time)}</p>
      </div>
      {#if canUndo && !writing}
        <button type="button" class="vesta-quiet" onclick={undo}>{VestaText.undo}</button>
      {/if}
    </header>

    <div class="vesta-scroll" bind:this={scrollEl}>
      <div class="vesta-page">
        <VestaScene hour={VestaText.light(talk.time)} />
        <div
          class="vesta-log"
          role="log"
          aria-label="Your chat with Vesta"
          tabindex="-1"
          bind:this={logEl}
        >
          {#each visibleLog as line}
            {#if line.mine}
              <p class="mine"><span class="visually-hidden">{'You: '}</span>{line.text}</p>
            {:else}
              <div class="hers">
                <img src="/art/vesta-face.webp" alt="" width="144" height="144" />
                <p><span class="visually-hidden">{'Vesta: '}</span>{line.text}</p>
              </div>
            {/if}
          {/each}
          {#if writing}
            <div class="hers">
              <img src="/art/vesta-face.webp" alt="" width="144" height="144" />
              <p class="flame">
                <svg viewBox="0 0 24 24" width="26" height="26" role="img" aria-label={VestaText.writing}>
                  <path
                    class="outer"
                    d="M12 2c1 4 6 6.200 6 12a6 6 0 0 1-12 0c0-2.600 1.300-4 2.400-5.400C9.700 7 11.600 5 12 2z"
                  />
                  <path
                    class="inner"
                    d="M12.200 10c.5 2 2.600 3 2.600 5.400a2.800 2.800 0 0 1-5.600 0c0-2.200 2.300-3 3-5.400z"
                  />
                </svg>
              </p>
            </div>
          {:else if now.help}
            <a class="btn vesta-help" href="/support">Find support</a>
          {/if}
        </div>
      </div>
    </div>

    <div class="vesta-replies">
      <div class="vesta-inner">
        {#if error !== null}
          <p class="vesta-error" role="alert">{error}</p>
        {/if}
        {#if typing}
          <form class="vesta-type" onsubmit={send}>
            <label for="vesta-food">{VestaText.ask}</label>
            <input
              id="vesta-food"
              autocomplete="off"
              enterkeyhint="send"
              maxlength={VESTA_REPLY_LONGEST}
              placeholder={VestaText.example}
              bind:value={typed}
              bind:this={boxEl}
            />
            <button type="submit" class="vesta-go" disabled={sending || !typed.trim()}
              >{VestaText.send}</button
            >
            <button type="button" class="vesta-quiet" onclick={() => (typing = false)}
              >{VestaText.never}</button
            >
          </form>
        {:else if !writing && ended}
          <div class="vesta-end">
            <a class="btn vesta-go" href="/today">{VestaText.leave}</a>
            <button type="button" class="vesta-quiet" onclick={load}>{VestaText.over}</button>
          </div>
        {:else if !writing}
          {#key now}
            <Choices
              options={now.replies.map((r) => r.text)}
              label="Your reply"
              onPick={pick}
            />
          {/key}
        {/if}
      </div>
      <p class="vesta-small">{VestaText.privacy} <a href="/support">Find support</a></p>
    </div>
  </div>
{:else if error !== null}
  <div class="narrow stack" style="--gap:16px">
    <p role="alert">{error}</p>
    <button type="button" class="btn btn-primary" onclick={load}>Try again</button>
    <a class="btn btn-plain" href="/today">{VestaText.leave}</a>
  </div>
{/if}
