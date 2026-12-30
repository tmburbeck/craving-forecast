<script lang="ts">
  import { setTitle } from '../lib/router.svelte';
  import { Brand } from '../components/shared';

  setTitle('Privacy policy · Salus');

  // Keep this in step with what the app actually does: storage (what's stored), auth (cookie, lockout),
  // push (notifications and the 2-day records), email (reset emails and contact-form messages only).
  const EFFECTIVE = 'December 25, 2026';
</script>

<div class="narrow stack policy" style="--gap:24px">
  <div class="row between">
    <Brand />
    <a class="btn btn-plain" href="/">Back to Salus</a>
  </div>

  <div class="stack" style="--gap:8px">
    <h1 class="heading">Privacy policy</h1>
    <p class="small muted">Effective {EFFECTIVE}</p>
    <p class="body">
      Salus keeps only what it needs to forecast your cravings and remind you about them. It has no ads,
      no tracking and no analytics, and it never sells or shares your data for marketing.
    </p>
  </div>

  <section class="stack" style="--gap:8px">
    <h2 class="title">What Salus keeps</h2>
    <ul class="body">
      <li>
        <b>Your account:</b> your email address and your password. The password is stored only as a salted hash, so no one can read it, including us.
      </li>
      <li>
        <b>Your quiz answers:</b> when you wake and sleep, your work schedule, your largest meal, what makes you graze, the meal you skip, your craving triggers, sweet or salty, and how you like to be nudged. Also your time zone, which is updated when you open Salus in a new one, and the hour your earlier check-ins had where you made them. You can see and change your answers under <b>Insights → Your quiz answers</b>.
      </li>
      <li>
        <b>Your go-tos, only if you add any:</b> the foods and activities you type in, so Salus can suggest them. Removing one deletes it.
      </li>
      <li>
        <b>Your check-ins:</b> the time, how strong the pull felt (kept as a number from 1 to 10), and any tags you picked for what was around it, such as TV, other people or low energy.
      </li>
      <li>
        <b>Your hunger, fullness, feelings and choices, only if you say yes:</b> your answers to "Are you physically hungry?" and "How does your body feel right now?" (with when it was asked: at the end of the day or any time; older answers may say before or after eating), a growling stomach tag, the feeling you tap (such as calm, stressed or lonely), what you choose after the wave and how strong the pull was, your answer when Salus asks later how it felt, and what helped if you tell it, including one of your go-tos if you pick it. Until December 2026 there was also a small evening question, and any answers to it are still kept. Salus asks before it keeps any of these. They aren't used in your forecast, with one exception: stressed and bored are also saved as tags, with or without this yes, and tags help name your craving windows. They can also shape the words of "Your week" in Insights, which is worked out when you open it and never saved. If you tap "I'll try it" there, Salus keeps what you chose and which week it was for until its result has been shown and you choose something else, or you stop and erase your answers. If irritable or restless makes Salus ask when you last ate, that answer isn't saved. You can stop and erase them any time under <b>Insights → Your check-in answers</b>.
      </li>
      <li>
        <b>GLP-1 mode, only if you turn it on:</b> where you say you are with your medicine (such as starting, settled or stopped) and when that changed, how eating feels when you answer that question, the meal reminder times you pick, and when you last said nothing had changed. If you're starting or starting again, also a copy of what your answers about past craving windows added up to that day, so newer ones can be told apart. This is health information, so it's kept only to adjust Salus for you: what it suggests, its reminders, and how much your older check-ins count in your forecast. Answers about how eating feels are deleted after 14 days, the next time you answer, or as soon as you say you've stopped. Turning the mode off under <b>Insights → GLP-1 medicine</b> erases all of it straight away.
      </li>
      <li>
        <b>Daily signals:</b> your answer to "How did you sleep?" (rested, a bit short or short). If you turn on Apple Health (on iPhone) or Health Connect (on Android), the app reads last night's sleep and yesterday's steps there, and sends one word for your sleep and one for how active you were. If you turn on your calendar, in the phone app or the Windows app, it sends whether you had back-to-back meetings. They are all off until you turn them on, and you can turn them off under <b>Insights</b>. Only these summaries leave your device, never your health records or calendar events.
      </li>
      <li>
        <b>Your evening checkout:</b> which evenings you answered or skipped it, the times of day you said cravings showed up (kept as which craving windows were right, and as entries like a check-in), and what Salus has learned from them.
      </li>
      <li>
        <b>Notification details</b>, if you turn notifications on: the delivery address and keys your browser or phone gives Salus, and short records of which notifications were sent so none goes out twice. Those records are cleared after 2 days. Also which kinds you turned off, and until when you paused them.
      </li>
      <li>
        <b>Messages you send through the <a href="/contact">contact form</a>:</b> your email and message are forwarded by email to the person who runs Salus, to answer you. They aren't stored in the Salus database.
      </li>
    </ul>
    <p class="body">
      Salus doesn't ask for or keep what you eat, your weight, which medicines you take, your doses, your location, your contacts or your photos. It doesn't record when anyone opens the <a href="/support">Find support</a> page.
    </p>
  </section>

  <section class="stack" style="--gap:8px">
    <h2 class="title">How it's used</h2>
    <ul class="body">
      <li>To build your hourly forecast and find your craving windows.</li>
      <li>
        To send the notifications you turned on: a heads-up before a craving window, one for the evening checkout, and meal reminders at the times you picked in GLP-1 mode. A reminder never mentions your medicine.
      </li>
      <li>
        To email you a password reset link when you ask for one, and to reply when you write through the contact form. Salus sends no other email.
      </li>
      <li>To keep your account safe, for example by locking it for 15 minutes after 5 wrong passwords.</li>
    </ul>
  </section>

  <section class="stack" style="--gap:8px">
    <h2 class="title">Who else handles it</h2>
    <p class="body">Salus uses a small number of services to run. Each one gets only what it needs for its job:</p>
    <ul class="body">
      <li><b>Render</b> runs the Salus server, and <b>Supabase</b> stores its database, both in the United States.</li>
      <li>
        <b>Cloudflare</b> delivers the web app. What you send to Salus, and your IP address, pass through it on the way to the server.
      </li>
      <li>
        <b>Brevo</b> sends password reset emails and forwards contact-form messages. It sees the email addresses and what's in those emails.
      </li>
      <li><b>GitHub</b> makes and stores any encrypted backups, described below.</li>
      <li>
        <b>Your browser or phone maker's notification service</b> (Apple, Google or Mozilla) delivers notifications. Each notification is encrypted before it leaves Salus, so that service can't read it.
      </li>
    </ul>
    <p class="body">Salus would share data otherwise only if the law required it.</p>
  </section>

  <section class="stack" style="--gap:8px">
    <h2 class="title">Cookies and storage on your device</h2>
    <ul class="body">
      <li>
        <b>One sign-in cookie</b> (<code>salus.auth</code>) keeps you signed in for up to 30 days, or until you sign out.
      </li>
      <li>
        A few small notes in your browser's storage remember that you've seen the welcome slides, the last day the opening animation played, whether you dismissed the notifications card or the GLP-1 card, and the last day you skipped the tip. They stay on your device.
      </li>
    </ul>
    <p class="body">
      There are no advertising, analytics or third-party cookies. Tips and the sleep note link to their sources on other websites, which have their own policies. Salus doesn't record which links you open.
    </p>
  </section>

  <section class="stack" style="--gap:8px">
    <h2 class="title">How long it's kept, and deleting it</h2>
    <p class="body">
      Your data is kept while you have an account. You can delete your account at any time from
      <b>Insights → Delete my account</b>. That erases your account and everything listed above from the database straight away,
      and stops notifications on every device. It can't be undone. Salus may also keep encrypted backups, in case the database is lost.
      Each one is deleted within 30 days, and with it any copy of what you erased.
    </p>
  </section>

  <section class="stack" style="--gap:8px">
    <h2 class="title">Your choices</h2>
    <ul class="body">
      <li>
        Turn notifications on or off at any time in <b>Insights → Notifications</b>, or in your phone or browser settings. Choose which kinds come, or pause them, under <b>What Salus sends you</b>.
      </li>
      <li>Skip any signal: the forecast still works from your quiz and check-ins.</li>
      <li>
        Download everything Salus keeps about you, or change your password, under <b>Insights → Your data and password</b>.
      </li>
      <li>
        Ask for a correction, deletion or anything else about your data through the <a href="/contact">contact form</a>. Salus answers within 30 days.
      </li>
    </ul>
  </section>

  <section class="stack" style="--gap:8px">
    <h2 class="title">Keeping it safe</h2>
    <p class="body">
      Everything travels over an encrypted (HTTPS) connection, passwords are stored only as salted hashes, and notifications are encrypted end to end.
      No system is perfectly secure, but if something ever went wrong with your data, Salus would tell you.
    </p>
  </section>

  <section class="stack" style="--gap:8px">
    <h2 class="title">Adults only</h2>
    <p class="body">
      Salus is for adults. Signing up on the web asks you to confirm you're 18 or older. Salus doesn't ask for or keep your date of birth. If you think someone under 18 has signed up, use the <a href="/contact">contact form</a> and the account will be deleted.
    </p>
  </section>

  <section class="stack" style="--gap:8px">
    <h2 class="title">Changes and contact</h2>
    <p class="body">
      If this policy changes, the new version will appear here with a new date at the top.
    </p>
    <p class="body">
      Questions or requests: use the <a href="/contact">contact form</a>. You'll get a reply by email.
    </p>
  </section>
</div>
