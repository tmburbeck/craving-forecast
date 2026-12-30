<script module lang="ts">
  import type { DailyTipDto } from '../lib/types';

  let cachedDate: string | null = null;
  let cachedTip: DailyTipDto | null = null;
</script>

<script lang="ts">
  import { onMount } from 'svelte';
  import { api } from '../lib/api';
  import { localDateKey, TodayText } from '../lib/presentation';
  import { Fold } from './shared';

  const dateKey = localDateKey();
  let tip = $state<DailyTipDto | null>(cachedDate === dateKey ? cachedTip : null);

  onMount(() => {
    if (tip) return;
    let cancelled = false;
    void api
      .getDailyTip(dateKey)
      .then((fetched) => {
        cachedDate = dateKey;
        cachedTip = fetched;
        if (!cancelled) tip = fetched;
      })
      .catch(() => {
        // leave empty if unreachable
      });
    return () => {
      cancelled = true;
    };
  });
</script>

<!-- One tip a day, the same all day. -->
<Fold title={TodayText.tip}>
  {#if tip}
    <p class="tip-text">{tip.text}</p>
    <p class="body">{tip.tryIdea}</p>
    <p class="small muted">
      {tip.evidenceText}: <a href={tip.url} target="_blank" rel="noopener noreferrer">{tip.source}</a>. Checked {tip.checked}.
    </p>
  {/if}
</Fold>
