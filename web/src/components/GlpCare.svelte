<script lang="ts">
  import { GlpCareText } from '../lib/presentation';
</script>

<!-- Shown whether or not the mode is on: nobody should have to turn something on to read this. The words are in GlpCareText. -->
<section class="card stack" style="--gap:14px" aria-labelledby="when-to-call">
  <h2 class="title" id="when-to-call">{GlpCareText.title}</h2>
  {#each GlpCareText.parts as part}
    <div class="stack" style="--gap:6px">
      <h3 class="label">{part.heading}</h3>
      <ul class="ideas body">
        {#each part.signs as sign}
          <li>{sign}</li>
        {/each}
      </ul>
      <p class="small body">{part.then}</p>
    </div>
  {/each}
  <div class="stack" style="--gap:6px">
    <h3 class="label">{GlpCareText.diabetesTitle}</h3>
    <p class="body">{GlpCareText.diabetes}</p>
  </div>
  <p class="small body">{GlpCareText.notEverything}</p>
  <details class="small body">
    <summary style="cursor:pointer;font-weight:600">Where this comes from</summary>
    <ul style="margin:8px 0 0;padding-left:20px">
      {#each GlpCareText.sources as source}
        <li><a href={source.url} target="_blank" rel="noopener">{source.name}</a>, {source.for}</li>
      {/each}
    </ul>
  </details>
</section>
