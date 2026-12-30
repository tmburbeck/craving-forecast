<!-- Sends each person to the right place: today, the quiz, sign-in, or the welcome slides on a first visit. -->
<script lang="ts">
  import { onMount } from 'svelte';
  import { Icon } from '../components/shared';
  import { navigate, setTitle } from '../lib/router.svelte';
  import { appState } from '../lib/state.svelte';

  setTitle('Salus');

  onMount(async () => {
    let reached = true;
    try {
      const me = await appState.refreshMe();
      if (me !== null) {
        navigate(me.hasProfile ? '/today' : '/quiz', { replace: true, noTransition: true });
        return;
      }
    } catch {
      reached = false;
    }

    // Offline, or the server is waking up. Whoever has been here may still be signed in, and Today offers to try again.
    let seen: string | null = null;
    try {
      seen = localStorage.getItem('salus.seenWelcome');
    } catch {
      seen = null;
    }
    navigate(seen === null ? '/welcome' : reached ? '/signin' : '/today', {
      replace: true,
      noTransition: true,
    });
  });
</script>

<div class="splash" role="status" aria-label="Loading Salus">
  <div class="logo"><Icon name="sprout" size={54} stroke="1.6" /></div>
  <div class="words">
    <span class="name">Salus</span><span class="body">Know your cravings before they arrive.</span>
  </div>
  <div class="loader" aria-hidden="true"></div>
</div>
