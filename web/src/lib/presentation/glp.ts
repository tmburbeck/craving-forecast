import type { Comfort, ForecastDto, GlpStage } from '../types';

export const GLP_MOST_MEALS = 6;

export const GlpText = {
  question: 'How does eating feel today?',
  change: 'Has anything changed with your medicine?',
  quietHint:
    "Hunger can be quiet with your medicine. If it's been a while since you ate, eat something, hungry or not.",
  returningHint:
    "Hunger may still be finding its way back. If it's been a while since you ate, eat something, hungry or not.",
  worthACall:
    "This has come up more than once lately. It's a good time to call your prescriber, even if it feels small.",

  offerTitle: 'Taking a GLP-1 medicine?',
  offerBody: 'Wegovy, Zepbound and others like them can turn hunger down. Salus can adjust to that.',

  startTitle: 'When hunger goes quiet',
  startLead:
    "GLP-1 medicines, such as Wegovy, Ozempic, Zepbound and Mounjaro, can turn hunger down. Then hunger alone can't tell you when to eat, so Salus can help in other ways.",
  whatChanges: [
    'Meal reminders at times you pick',
    'One tap for how eating feels',
    'Ideas for starting, changing dose, pausing, stopping or starting again',
    'A forecast that keeps up as your appetite changes',
  ] as readonly string[],
  keeps:
    "If you turn this on, Salus keeps where you are with your medicine, how eating feels, and your reminder times. It doesn't ask which medicine or dose you take. None of it is sold or used for ads, and turning the mode off erases it.",

  meals: "Pick any times that suit you. The reminder doesn't mention your medicine.",
  turnOff:
    'Turn this off and erase what it kept? Your check-ins and ratings stay, and your forecast goes back to using all of them.',

  /** What Insights says beside the way in. Null/undefined: the mode is off. */
  setting(stage: GlpStage | null | undefined): string {
    return stage
      ? `On. You're here: ${GlpText.label(stage).toLowerCase()}.`
      : 'If you take one, such as Wegovy or Zepbound, Salus can adjust to a quieter appetite.';
  },

  /** One idea a day, worded to follow "One idea for today:". */
  todaysIdea(stage: GlpStage, day: Date = new Date()): string {
    const ideas = GlpText.ideas(stage);
    const startOfYear = new Date(day.getFullYear(), 0, 0);
    const dayOfYear = Math.floor((day.getTime() - startOfYear.getTime()) / 86_400_000);
    const idea = ideas[((dayOfYear % ideas.length) + ideas.length) % ideas.length];
    return idea[0].toLowerCase() + idea.slice(1);
  },

  heading(stage: GlpStage): string {
    return stage === 'Stopped' ? 'After your medicine' : 'With your medicine';
  },

  label(stage: GlpStage): string {
    switch (stage) {
      case 'Starting':
        return 'Just starting';
      case 'DoseChange':
        return 'Changing dose';
      case 'Steady':
        return 'Settled on it';
      case 'Pausing':
        return 'Pausing or planning to stop';
      case 'Stopped':
        return 'Stopped';
      default:
        return 'Starting again';
    }
  },

  lead(stage: GlpStage): string {
    switch (stage) {
      case 'Starting':
        return "Hunger can go quiet, and that takes some getting used to. Not feeling hungry isn't a reason to skip a meal.";
      case 'DoseChange':
        return "Things can feel new again for a while. Not feeling hungry isn't a reason to skip a meal.";
      case 'Steady':
        return 'Hunger may stay quiet, so regular meals can do some of its job.';
      case 'Pausing':
        return "Hunger and cravings may come back. That's expected. It's your appetite returning, not something you did.";
      case 'Stopped':
        return "Hunger and cravings often come back. That's expected, and you haven't done anything wrong. If you're hungry, eat.";
      default:
        return "This is a new start for your appetite too. If you haven't yet, talk with your prescriber before you begin again.";
    }
  },

  ideas(stage: GlpStage): readonly string[] {
    switch (stage) {
      case 'Steady':
        return [
          'Regular meals, even when hunger is quiet',
          'Protein first: eggs, beans, fish, yogurt, tofu',
          'Beans, fruit, vegetables or whole grains, added gradually, with plenty to drink',
          'Something that works your muscles, such as bands, stairs or chair exercises, if that suits you',
        ];
      case 'Pausing':
        return [
          "Regular meals, so hunger doesn't arrive all at once",
          "Ride the wave when a craving comes and you're not hungry",
          'A talk with your prescriber about how to pause or stop',
        ];
      case 'Stopped':
        return [
          'Regular meals while hunger finds its way back',
          'Food you enjoy, within easy reach',
          "Ride the wave when a craving comes and you're not hungry",
          'A catch-up with your prescriber',
        ];
      default:
        return [
          'Small meals, closer together',
          'Sips through the day, not just at meals',
          'Plainer, less greasy food while your stomach settles',
          'A meal reminder at times that suit you',
        ];
    }
  },

  forecast(stage: GlpStage): string {
    return stage === 'Starting' || stage === 'Restarting'
      ? "Your forecast is learning you afresh, because your appetite may be different now. It isn't using your check-ins or ratings from before."
      : 'Your forecast is leaning on your newest check-ins, because your appetite may be changing.';
  },

  answer(answer: Comfort): string {
    switch (answer) {
      case 'Fine':
        return 'Fine';
      case 'Nauseous':
        return 'Nauseous';
      case 'TooFull':
        return 'Too full';
      case 'HardToEat':
        return "Can't eat or drink much";
      default:
        return 'Skip';
    }
  },

  reply(answer: Comfort): string | null {
    switch (answer) {
      case 'Fine':
        return 'Noticed. Thanks.';
      case 'Nauseous':
        return "That's unpleasant. Small, plain meals and slow sips can sit more easily. Some people like ginger or peppermint tea.";
      case 'TooFull':
        return 'Smaller meals, closer together, can feel more comfortable. You can always come back to food later.';
      case 'HardToEat':
        return "Take small sips often, and a few bites when you can. If you can't keep fluids down, call your prescriber or doctor today.";
      default:
        return null;
    }
  },
};

export interface GlpCarePart {
  heading: string;
  signs: readonly string[];
  then: string;
}

export interface GlpCareSource {
  name: string;
  url: string;
  for: string;
}

export const GlpCareText = {
  title: 'When to call someone',
  parts: [
    {
      heading: 'Stop taking it and get medical help right away for',
      signs: [
        'Swelling of your face, lips, tongue or throat',
        'Trouble breathing or swallowing',
        'Fainting or feeling dizzy, or a very rapid heartbeat',
        'A severe rash or itching',
      ],
      then: 'These can be a serious allergic reaction. Call 911 if breathing is hard, your throat is swelling or someone faints.',
    },
    {
      heading: 'Call your prescriber or doctor right away for',
      signs: [
        "Severe stomach pain that won't go away, with or without vomiting. It may spread to your back. The medicine guides say to stop taking the medicine and call.",
        "Nausea, vomiting or diarrhea that won't go away, or not being able to keep fluids down",
        'Pain in your upper stomach, fever, yellow skin or eyes, or clay-colored stools',
        'Sudden loss of vision, blurry vision, or a dark area in what you see',
      ],
      then: "Can't reach them? Go to urgent care or an emergency room.",
    },
  ] as readonly GlpCarePart[],

  diabetesTitle: 'If you have diabetes',
  diabetes:
    'Feeling shaky, sweaty, dizzy or confused, or a fast heartbeat, can be low blood sugar. Follow your diabetes plan right away. If someone passes out, call 911.',
  notEverything: "This isn't the full list, and Salus isn't medical care. Your medicine's own guide comes first.",

  sources: [
    {
      name: 'Zepbound medication guide',
      url: 'https://pi.lilly.com/us/zepbound-us-mg.pdf',
      for: 'for when to call',
    },
    {
      name: 'Wegovy safety information',
      url: 'https://www.wegovy.com/obesity/wegovy-side-effects.html',
      for: 'for when to call',
    },
    {
      name: 'Advice from four nutrition and obesity groups, 2025',
      url: 'https://pmc.ncbi.nlm.nih.gov/articles/PMC12304835/',
      for: 'for the eating and movement ideas',
    },
    {
      name: 'Harvard Health, 2026',
      url: 'https://www.health.harvard.edu/staying-healthy/weaning-off-a-glp-1-tips-for-the-transition',
      for: 'for hunger returning after stopping',
    },
  ] as readonly GlpCareSource[],
};

export const MealReminders = {
  title: 'Time for something to eat?',
  body: 'Hungry or not, food helps you through the day. Small is fine.',

  /** The hours to pick from: the ones the forecast treats as awake, starting from 4 AM. */
  choices(f: ForecastDto): number[] {
    const awake = new Set(f.hours.filter((h) => h.baseline > 0).map((h) => h.hour));
    const out: number[] = [];
    for (let i = 0; i < 24; i++) {
      const h = (4 + i) % 24;
      if (awake.has(h)) out.push(h);
    }
    return out;
  },
};
