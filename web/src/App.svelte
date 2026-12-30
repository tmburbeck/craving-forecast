<script lang="ts">
  import { onMount, type Component } from 'svelte';
  import { router, type RouteName } from './lib/router.svelte';
  import AppLayout from './layouts/AppLayout.svelte';
  import PlainLayout from './layouts/PlainLayout.svelte';

  import Index from './pages/Index.svelte';
  import Welcome from './pages/Welcome.svelte';
  import Account from './pages/Account.svelte';
  import Forgot from './pages/Forgot.svelte';
  import ResetPassword from './pages/ResetPassword.svelte';
  import Quiz from './pages/Quiz.svelte';
  import QuizAnswers from './pages/QuizAnswers.svelte';
  import YourAccount from './pages/YourAccount.svelte';
  import DeleteAccount from './pages/DeleteAccount.svelte';
  import Today from './pages/Today.svelte';
  import CheckIn from './pages/CheckIn.svelte';
  import CheckInEat from './pages/CheckInEat.svelte';
  import CheckInPull from './pages/CheckInPull.svelte';
  import CheckInWave from './pages/CheckInWave.svelte';
  import CheckInDone from './pages/CheckInDone.svelte';
  import Insights from './pages/Insights.svelte';
  import Week from './pages/Week.svelte';
  import Vesta from './pages/Vesta.svelte';
  import Glp1 from './pages/Glp1.svelte';
  import YourGoTos from './pages/YourGoTos.svelte';
  import Help from './pages/Help.svelte';
  import Privacy from './pages/Privacy.svelte';
  import Support from './pages/Support.svelte';
  import Contact from './pages/Contact.svelte';
  import NotFound from './pages/NotFound.svelte';

  const PAGES: Record<RouteName, Component> = {
    index: Index,
    welcome: Welcome,
    signin: Account,
    signup: Account,
    forgot: Forgot,
    'reset-password': ResetPassword,
    quiz: Quiz,
    'quiz-answers': QuizAnswers,
    'your-account': YourAccount,
    'delete-account': DeleteAccount,
    today: Today,
    checkin: CheckIn,
    'checkin-eat': CheckInEat,
    'checkin-unsure': CheckInEat,
    'checkin-pull': CheckInPull,
    'checkin-wave': CheckInWave,
    'checkin-done': CheckInDone,
    insights: Insights,
    week: Week,
    vesta: Vesta,
    'glp-1': Glp1,
    'go-tos': YourGoTos,
    help: Help,
    privacy: Privacy,
    support: Support,
    contact: Contact,
    'not-found': NotFound,
  };

  onMount(() => router.init());

  const Page = $derived(PAGES[router.route.name] ?? NotFound);
</script>

{#if router.route.layout === 'app'}
  <AppLayout>
    {#key router.route.name}
      <Page />
    {/key}
  </AppLayout>
{:else}
  <PlainLayout>
    {#key router.route.name}
      <Page />
    {/key}
  </PlainLayout>
{/if}
