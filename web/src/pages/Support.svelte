<script lang="ts">
  import { setTitle } from '../lib/router.svelte';
  import { Brand } from '../components/shared';

  setTitle('Find support · Salus');
</script>

<!-- Open to everyone, signed in or not. It makes no request to the server, so nobody's visit is recorded.
     Numbers and hours come from allianceforeatingdisorders.com/find-treatment; check them there before changing them. -->
<div class="narrow stack" style="--gap:20px">
  <div class="row between">
    <Brand />
    <a class="btn btn-plain" href="/">Back to Salus</a>
  </div>

  <div class="stack" style="--gap:8px">
    <h1 class="heading">Some things deserve a person</h1>
    <p class="body">
      If food is taking up more room in your life than you'd like, or eating has started to feel harder, talking to someone can help. You can keep using Salus either way.
    </p>
  </div>

  <section class="card soft stack" style="--gap:10px" aria-labelledby="talk">
    <h2 class="title" id="talk">Talk about food and eating</h2>
    <a class="btn btn-primary" href="tel:+18666621235">Call 866-662-1235</a>
    <p class="small body">
      Licensed therapists at the <a
        href="https://www.allianceforeatingdisorders.com/find-treatment/"
        target="_blank"
        rel="noopener">National Alliance for Eating Disorders</a
      >, weekdays 9 a.m. to 7 p.m. Eastern.
    </p>
  </section>

  <section class="card stack" style="--gap:10px" aria-labelledby="now">
    <h2 class="title" id="now">If you're in crisis, any time</h2>
    <div class="wrap">
      <a class="btn pill" href="tel:988">Call 988</a>
      <a class="btn pill" href="sms:988">Text 988</a>
      <a class="btn pill" href="sms:741741?&body=ALLIANCE">Text ALLIANCE to 741741</a>
    </div>
    <p class="small body">In an emergency, call 911 or go to the nearest hospital.</p>
  </section>

  <p class="small body">
    These numbers work in the US. Anywhere else, a local doctor or your local emergency number is a good place to start.
  </p>
  <p class="small muted">
    Salus isn't medical care. Opening this page changes nothing in the app, and Salus doesn't record that you were here.
  </p>
</div>
