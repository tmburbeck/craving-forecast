<script lang="ts">
  import { onDestroy, onMount, type Snippet } from 'svelte';
  import { SignedOutError } from '../lib/api';
  import { isActivePath, navigate, router } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';
  import Brand from '../components/shared/Brand.svelte';
  import Icon from '../components/shared/Icon.svelte';

  interface Props {
    children: Snippet;
  }

  let { children }: Props = $props();

  let ready = $state(false);
  let error = $state(false);
  let status = $state("Getting today's forecast");

  const onCheckIn = $derived(router.currentPath === '/checkin' || router.currentPath.startsWith('/checkin/'));
  const fillsScreen = $derived(router.currentPath === '/week' || router.currentPath === '/vesta');

  async function onReturn() {
    if (onCheckIn || fillsScreen || !appState.forecast) return;
    try {
      if (appState.isToday) {
        await appState.refreshAsks();
      } else {
        await appState.load();
      }
    } catch {
      // what's on screen still works, and the next tap will say if something is wrong
    }
  }

  async function load() {
    error = false;
    status = "Getting today's forecast";
    try {
      const me = appState.me ?? (await appState.refreshMe());
      if (!me) {
        navigate('/signin', { replace: true, noTransition: true });
        return;
      }
      if (!me.hasProfile) {
        navigate('/quiz', { replace: true, noTransition: true });
        return;
      }
      if (!appState.forecast) {
        await appState.load();
      }
      ready = true;
      window.salusGarden?.onReturn(onReturn);
    } catch (e) {
      if (e instanceof SignedOutError) {
        appState.reset();
        navigate('/signin', { replace: true, noTransition: true });
        return;
      }
      error = true;
      status = "Couldn't reach Salus. Check your connection and try again.";
    }
  }

  onMount(() => {
    void load();
  });

  onDestroy(() => {
    window.salusGarden?.onReturn(null);
  });
</script>

{#if ready && appState.forecast}
  <div class="shell">
    <nav class="bar top-bar" aria-label="Main" hidden={fillsScreen}>
      <Brand />
      <a
        class={['tab', isActivePath('/today') && 'active']}
        aria-current={isActivePath('/today') ? 'page' : undefined}
        href="/today">Today</a
      >
      <a
        class={['tab', isActivePath('/insights') && 'active']}
        aria-current={isActivePath('/insights') ? 'page' : undefined}
        href="/insights">Insights</a
      >
      <a
        class={['tab', isActivePath('/help') && 'active']}
        aria-current={isActivePath('/help') ? 'page' : undefined}
        href="/help">Help</a
      >
      <a class="tab go" href="/checkin">Check in</a>
    </nav>
    <main>
      {@render children()}
    </main>
    <div class="turn-stage" aria-hidden="true"></div>
    <nav class="bar bottom-bar" aria-label="Main" hidden={onCheckIn || fillsScreen}>
      <a
        class={['tab', isActivePath('/today') && 'active']}
        aria-current={isActivePath('/today') ? 'page' : undefined}
        href="/today">Today</a
      >
      <a class="tab go" href="/checkin">Check in</a>
      <a
        class={['tab', isActivePath('/insights') && 'active']}
        aria-current={isActivePath('/insights') ? 'page' : undefined}
        href="/insights">Insights</a
      >
    </nav>
  </div>
{:else}
  <div class="splash" role="status" aria-label="Loading your forecast">
    <div class="logo"><Icon name="sprout" size={54} stroke="1.6" /></div>
    <div class="words"><span class="name">Salus</span><span class="body">{status}</span></div>
    {#if error}
      <button type="button" class="btn btn-primary" style="max-width:220px" onclick={load}
        >Try again</button
      >
    {:else}
      <div class="loader" aria-hidden="true"></div>
    {/if}
  </div>
{/if}
