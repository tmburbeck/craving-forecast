<script lang="ts">
  import { Notes } from '../lib/presentation';
  import { setTitle } from '../lib/router.svelte';
  import { Brand, Icon } from '../components/shared';

  setTitle('Help & FAQ · Salus');

  const DAILY_TIPS_CHECKED = 'December 2026';

  interface FaqSection {
    group: string;
    items: readonly [string, string][];
  }

  // Answers describe what the app does today. Keep the numbers in step with the code:
  // ZoneDetector.Threshold (55%), NudgePlanner.LeadTime (30 min), Checkout.HoursBeforeBed (2) and SendAt (an hour before bed, 10:30 PM at the latest), reset links (1 hour), lockout (5 tries, 15 min).
  const SECTIONS: readonly FaqSection[] = [
    {
      group: 'Getting started',
      items: [
        [
          'What does Salus do?',
          '<p>It helps you eat in a more natural way, without a food diary. You take a one-minute quiz and tell Salus what a craving feels like now and then. It learns the hours when cravings tend to hit you, your <b>craving windows</b>. Turn on notifications, and it gives you a heads-up before each one with an idea that fits.</p>',
        ],
        [
          'What is a craving window?',
          "<p>A stretch of the day when cravings look most likely: usually 55% or more in the forecast or, on a quieter day, just the strongest hour. On <b>Today</b> they're where the hills rise highest. Drag along the hills to look at any part of your day in words, then tap <b>Back to now</b>. A window isn't a warning. It's a heads-up, so you can decide what sounds good.</p>",
        ],
        [
          'How can Salus predict anything on day one?',
          "<p>The quiz matches you to one or more craving patterns, such as an <i>Afternoon dip</i>, and Salus starts from those. As you check in, your own data takes over: up to half of the forecast by day 7 and up to all of it by day 14. <b>Insights</b> says in plain words what it has noticed, and what is still a guess. Once you've answered on at least three days of a week, it also offers <b>Your week</b> from the Monday after: a few slides on when cravings came, what was around them, what's working and one thing to try. If you tap <b>I'll try it</b>, the next one says what changed. There's nothing extra to log.</p>",
        ],
        [
          'Do I need to log what I eat?',
          "<p>No. Salus never asks what you ate. It only asks whether you're hungry, what the pull is like, and optionally what's around it. There's nothing to count, weigh or add up.</p>",
        ],
        [
          'How much do I have to do?',
          "<p>Very little. The quiz takes about a minute and you do it once, though you can change an answer any time. After that, every question is optional, and a check-in is a few taps. A day with Salus has three small parts: one tap about your sleep, a heads-up before each craving window, and a short checkout in the evening. With notifications on, Salus comes to you, so there's nothing to remember.</p>",
        ],
        [
          'My hours changed. Can I redo the quiz?',
          '<p>You can change any answer without starting over. Go to <b>Insights → Make it yours</b> and tap <b>Change my answers</b>. Your check-ins stay, and your forecast moves to your new hours. Salus sets aside what it learned about craving windows whose hours have changed.</p>',
        ],
        [
          'Does Salus work for night shifts?',
          '<p>Yes. For your wake-up time and bedtime, tap <b>Another time</b> to pick any hour, and choose <b>Night shift</b> for work. Your craving windows, your heads-ups and the checkout then follow your day, wherever it falls on the clock. If your shifts rotate, change your answers when a new stretch begins.</p>',
        ],
        [
          'What happens when I travel?',
          '<p>Open Salus when you arrive and it moves to the local time by itself. Your patterns come with you, so an afternoon craving at home is still an afternoon craving there.</p>',
        ],
        [
          'What if I stop checking in for a while?',
          "<p>Nothing is lost, and there's nothing to catch up on. Salus keeps forecasting from your quiz and whatever it has learned so far. It gets to know your days more slowly without check-ins, and it picks up again whenever you do.</p>",
        ],
        [
          'Who is Salus for?',
          '<p>Adults, 18 or older, who are tired of logging, counting and tracking, and want eating to feel more natural. Maybe you kept a food diary for years, or maybe it never stuck. Logging every meal is a lot of work, and many people stop. Salus is made to ask less of you.</p>',
        ],
        [
          "What if I'm actually hungry?",
          `<p>${Notes.hunger} Eating is never a slip, a miss or something to make up for.</p>`,
        ],
        [
          'Are any foods off limits?',
          "<p>No. Salus doesn't sort foods into good and bad, and it has no meal plan. Its ideas and daily tips are about things you might enjoy adding, such as beans in a soup or fruit with yogurt. You decide what sounds good.</p>",
        ],
        // Checked December 2026. The claims are about the approaches, never about Salus, and stay as modest as the reviews are.
        [
          'Is this intuitive eating or mindful eating?',
          "<p>Salus shares ideas with both: noticing hunger and fullness, and eating without counting. It isn't a program or a course in either one.</p>" +
            '<p>Research on these approaches is encouraging but still early. <a href="https://pubmed.ncbi.nlm.nih.gov/35400300/" target="_blank" rel="noopener">A review of nine studies</a> found that people in intuitive eating programs reported relying more on their own hunger and fullness. <a href="https://pmc.ncbi.nlm.nih.gov/articles/PMC12465136" target="_blank" rel="noopener">A review of 24 trials</a> found that mindfulness programs made food cravings a little less strong, though not less frequent, and rated that evidence as low certainty. Salus itself hasn\'t been tested in a study.</p>',
        ],
      ],
    },
    {
      group: 'Daily use',
      items: [
        [
          'How do I check in?',
          "<p>Tap <b>Check in</b>. If you're hungry, that's your answer: enjoy some food. If not, slide the flower open until it matches the pull and, if you like, tag what's around it. Then note it and go, or take a few slow breaths with the wave first. Check in whenever you notice a craving, especially around your craving windows. Each check-in makes the forecast a little more yours, and there's no number to reach.</p>",
        ],
        [
          'Is there a quicker way to check in?',
          "<p>Yes. Press and hold the Salus icon and tap <b>Check in</b>. It works in the phone app, and on Android phones and computers where you've installed the web app. The web app on an iPhone or iPad doesn't have this yet, because Apple doesn't offer it there.</p>",
        ],
        [
          'Does Salus remember if I was hungry?',
          "<p>Only if you say yes. The first time you check in, Salus asks whether it can remember your hunger and fullness answers, how you're feeling, what you choose after the wave, how it felt later, and what helped. If you say yes, it asks one small question when you open it again, between 20 minutes and 4 hours after your choice. It also keeps how your body feels at the evening checkout. You can skip both. Salus doesn't show totals of these answers or use them to change how strong your forecast looks. They can shape the words in <b>Your week</b>, such as a feeling that came up often or eating that felt better than you expected. To change your mind, go to <b>Insights</b>: <b>Stop remembering</b> also erases what was kept. Stressed and bored are saved as tags with a check-in either way, like TV or low energy.</p>",
        ],
        [
          'What is "What\'s been helping"?',
          '<p>A short list in <b>Insights</b>, made from your own answers. When a craving has eased, or eating felt better than you expected, Salus asks what helped. Pick one, or skip it. After the wave, Salus reminds you of something from your list. An answer leaves the list after three months, and <b>Stop remembering</b> erases it.</p>',
        ],
        [
          'What is "How does your body feel right now?"',
          '<p>A way to notice hunger and fullness in words, from <i>very hungry</i> to <i>too full</i>, with <i>not sure</i> always there. Open it on Today whenever you like: <b>Take a moment</b>. The evening checkout asks it once too, and you can skip it. Your answer is kept only if you said yes to Salus remembering your answers. No answer is better than another, and none of them changes your forecast.</p>',
        ],
        [
          'Where do the daily tips come from?',
          `<p>Each one was written from a source you can open, such as a published study or a health agency, last checked in ${DAILY_TIPS_CHECKED}. The small print says how sure the evidence is: a trial tested it, or studies only saw a link. Tips are ideas to enjoy, not goals, and nothing tracks whether you try them. <b>Not today</b> hides the tip until tomorrow.</p>`,
        ],
        [
          'What is the evening checkout?',
          "<p>One short look back, on Today from about two hours before your usual bedtime. Tap the times of day when cravings showed up, or <b>Hardly any</b>, and then how your body feels right now. The first answer shows Salus which of its craving windows were right, so it doesn't need to ask after each one. The second never changes your forecast. <b>Not tonight</b> skips it, and a skipped evening counts for nothing.</p>",
        ],
        [
          'Why does it ask how I slept?',
          "<p>Cravings often feel stronger after a poor night's sleep, so one tap each morning helps the forecast. Only <i>rested</i>, <i>a bit short</i> or <i>short</i> is saved, never hours. It then shows as a colored dot at the top of Today. Tap the dot to see where the words come from, or to change your answer.</p>",
        ],
        [
          'Why did my craving windows change?',
          "<p>That's Salus learning. Your check-ins, your sleep answer and your evening checkout all move the forecast, and Friday evenings and Sunday afternoons have their own patterns.</p>",
        ],
      ],
    },
    {
      group: 'Notifications',
      items: [
        [
          'When will Salus notify me?',
          "<ul><li><b>30 minutes before each craving window</b>, with a short message and one idea: something to eat or something to do, depending on your quiz answers. None come during the hours you said you're usually asleep.</li>" +
            "<li><b>Once in the evening</b>, about an hour before your usual bedtime and never after 10:30 PM unless you're up at night, for the checkout. Skipped if you've already done it.</li></ul>" +
            "<p>If you turn on meal reminders in GLP-1 mode, those come at the times you pick. Salus doesn't send anything else.</p>",
        ],
        [
          'Can I turn some of them off, or take a break?',
          '<p>Yes. Under <b>Insights → What Salus sends you</b>, turn the heads-ups or the evening checkout off on their own, or tap <b>Pause for a day</b> to stop both for 24 hours. They come back by themselves. These choices are the same on every device. Meal reminders in GLP-1 mode keep their own times.</p>',
        ],
        [
          'Can Salus suggest foods and activities I like?',
          '<p>Yes. Go to <b>Insights → Make it yours</b> and tap <b>See my go-tos</b>, then add foods you enjoy and things you like to do. Salus suggests yours first, in your words, and takes turns with them. They can show on your lock screen, so leave out anything private.</p>',
        ],
        [
          'How do I turn notifications on?',
          '<p>Tap <b>Turn on notifications</b> on Today, or go to <b>Insights → Notifications</b>. Allow notifications when your phone or browser asks, then tap <b>Send a test</b> to check one arrives.</p>',
        ],
        [
          'How do I get notifications on an iPhone or iPad?',
          '<p>Apple only allows them once Salus is on your Home Screen (iOS 16.4 or newer):</p><ol><li>Open Salus in <b>Safari</b>.</li><li>Tap <b>Share</b>, then <b>Add to Home Screen</b>.</li><li>Open Salus from the new icon and sign in. The Home Screen app keeps its own sign-in, separate from Safari.</li><li>Turn notifications on as above.</li></ol>',
        ],
        [
          "I'm not getting notifications.",
          "<p>Check <b>Insights → Notifications</b>: it says whether they're on for this device. Then check your phone's settings (on iPhone, <b>Settings → Notifications → Salus</b>) and that a Focus mode isn't hiding them. <b>Send a test</b> shows whether delivery works. Notifications are set per device, so turn them on on each one you use.</p>",
        ],
      ],
    },
    {
      group: 'Your account',
      items: [
        [
          'I forgot my password.',
          "<p>On the sign-in screen, tap <b>Forgot your password?</b> and enter your email. Salus sends a link that works once, for an hour. If it doesn't arrive within a few minutes, check your junk or spam folder.</p>",
        ],
        [
          'Can I change my password?',
          "<p>Yes. Go to <b>Insights → Your data and password</b>. You'll need your current one. Your other devices will ask you to sign in again within the hour.</p>",
        ],
        [
          'Can I download my data?',
          '<p>Yes. <b>Insights → Your data and password</b> gives you everything Salus keeps about you in one file. It holds your check-ins and answers, so keep it somewhere private.</p>',
        ],
        [
          'It says my account is locked.',
          '<p>After 5 wrong passwords in a row, Salus locks the account for 15 minutes to keep it safe. Wait and try again, or reset your password, which unlocks it straight away.</p>',
        ],
        [
          'Can I use Salus on more than one device?',
          "<p>Yes. Sign in with the same account on your phone, iPad, computer or the Windows app and you'll see the same forecast everywhere. Notifications are turned on separately on each device.</p>",
        ],
        [
          'Does Salus work with a GLP-1 medicine?',
          '<p>Yes. Medicines such as Wegovy or Zepbound can turn hunger down, so hunger alone can\'t tell you when to eat. <a href="/glp-1">GLP-1 mode</a> is optional. It offers meal reminders, asks how eating feels, adjusts your forecast when your medicine changes, and lists when to call someone. It covers starting, changing dose, pausing, stopping and starting again. It works in every Salus app.</p><p>Salus doesn\'t ask which medicine or dose you take, and it can\'t replace your prescriber.</p>',
        ],
        [
          'What does Salus keep about me?',
          '<p>Your email, your quiz answers, your time zone, any go-tos you add, which notifications you want, your check-ins (how strong the pull felt and any tags), your sleep answer (rested, a bit short or short) and when cravings showed up, from your evening checkout. If you said yes to remembering your check-in answers, also whether you were hungry, how hungry or full you felt, how you were feeling, what you chose after the wave, how it felt later and what helped. If you turned on GLP-1 mode, also the stage you picked, your meal reminder times and your recent answers about how eating feels. The web app doesn\'t read any health or calendar data. In the phone app you can turn on Apple Health or Health Connect and your calendar, and in the Windows app your calendar. Then only a word for your sleep and activity and a yes or no for back-to-back meetings leave your device, never the details. The <a href="/privacy">privacy policy</a> has the details.</p>',
        ],
        [
          'Can I delete my account?',
          "<p>Yes. Go to <b>Insights</b> and tap <b>Delete my account</b> at the bottom, then enter your password to confirm. " +
            'Your account, check-ins, quiz answers and everything Salus learned about you are erased for good, and notifications stop on every device. ' +
            "It can't be undone, but you're welcome to sign up again and start fresh.</p>",
        ],
      ],
    },
    {
      group: 'Support',
      items: [
        [
          'Is Salus medical advice?',
          "<p>No. Salus describes general patterns in hunger and cravings to help you plan ahead. It isn't medical care, and it doesn't promise a health result.</p>",
        ],
        [
          "What if I'd like to talk to someone?",
          '<p>If food or eating has started to feel harder, talking to a person can help. <a href="/support">Find support</a> lists people you can call. Opening it changes nothing in Salus, and Salus doesn\'t record that you looked.</p>',
        ],
      ],
    },
  ];
</script>

<div class="narrow stack faq" style="--gap:24px">
  <div class="row between">
    <Brand />
    <a class="btn btn-plain" href="/">Back to Salus</a>
  </div>
  <div class="stack" style="--gap:8px">
    <h1 class="heading">Help & FAQ</h1>
    <p class="body">Quick answers about how Salus works. Tap a question to open it.</p>
  </div>

  {#each SECTIONS as section}
    <section class="stack" style="--gap:4px" aria-label={section.group}>
      <h2 class="caps">{section.group}</h2>
      <div class="card" style="padding:4px 16px">
        {#each section.items as [q, a]}
          <details>
            <summary>
              <span>{q}</span>
              <span class="chev" aria-hidden="true"><Icon name="back" size={16} stroke="2.2" /></span>
            </summary>
            <div class="answer">{@html a}</div>
          </details>
        {/each}
      </div>
    </section>
  {/each}

  <p class="small muted center">
    Still stuck? Sign out and back in from Insights, ask for a password reset from the sign-in screen, or send a message.
  </p>
  <p class="small muted center">
    <a href="/support">Find support</a> · <a href="/contact">Contact Salus</a> ·
    <a href="/privacy">Privacy policy</a>
  </p>
</div>
