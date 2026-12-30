<script module lang="ts">
  import { DayLandscape, localDateKey } from '../lib/presentation';
  import type { VestaChatDto, VestaReply, VestaSaid, VestaTime } from '../lib/types';

  const TALKED_KEY = 'salus.vestaTalked';

  /** Which chat of which day was finished, on this device only, so her opening line isn't asked twice. */
  function which(time: VestaTime): string {
    return `${localDateKey()} ${time}`;
  }

  export function rememberVestaTalk(time: VestaTime): void {
    try {
      localStorage.setItem(TALKED_KEY, which(time));
    } catch {
      // storage blocked
    }
  }

  /** The color of the light at an hour, as a class from theme.css. */
  export function lightClass(hour: number): string {
    return `light-${DayLandscape.lightAt(hour).toLowerCase()}`;
  }

  export interface VestaLine {
    mine: boolean;
    text: string;
  }

  /** One chat with Vesta as the web and phone apps show it. It lives only as long as the screen does. */
  export class VestaTalk {
    private readonly _chat: VestaChatDto;
    private readonly _steps: Record<string, VestaSaid>;
    private readonly _past: { now: VestaSaid; lines: number }[] = [];
    private readonly _log: VestaLine[] = [];

    now: VestaSaid;

    constructor(chat: VestaChatDto) {
      this._chat = chat;
      this._steps = { ...chat.steps };
      this.now = this.say(chat.steps[chat.start]);
    }

    get time(): VestaTime {
      return this._chat.time;
    }

    get log(): readonly VestaLine[] {
      return this._log;
    }

    get ended(): boolean {
      return this.now.replies.length === 0;
    }

    get canUndo(): boolean {
      return this._past.length > 0;
    }

    pick(reply: VestaReply): void {
      this.reply(reply.text, this._steps[reply.next]);
    }

    typed(text: string, answer: VestaChatDto): void {
      for (const [id, said] of Object.entries(answer.steps)) {
        this._steps[id] = said;
      }
      this.reply(text, answer.steps[answer.start]);
    }

    undo(): void {
      const before = this._past.pop();
      if (!before) return;
      this._log.splice(before.lines);
      this.now = before.now;
    }

    private reply(mine: string, next: VestaSaid): void {
      this._past.push({ now: this.now, lines: this._log.length });
      this._log.push({ mine: true, text: mine });
      this.now = this.say(next);
    }

    private say(said: VestaSaid): VestaSaid {
      this._log.push({ mine: false, text: said.line });
      return said;
    }

    /** How long Vesta seems to write, in milliseconds: a little longer for more words, and never long. */
    get pause(): number {
      return Math.min(1500, 600 + this.now.line.length * 7);
    }
  }

  /** The words around a chat with Vesta. Her own lines stay on the server, so only people who have her ever receive them. */
  export const VestaText = {
    name: 'Vesta',
    portrait: 'Vesta, a weathered stone bust of the goddess, with a little moss',
    open: 'Talk with Vesta',
    again: "The fire's still going, if you'd like to talk again.",
    ask: 'What sounds good?',
    example: 'Any food at all',
    send: 'Tell Vesta',
    never: 'Never mind',
    privacy: "Vesta's lines are written ahead of time. Salus doesn't keep what you say to her.",
    undo: 'Undo reply',
    over: 'Start over',
    leave: 'Back to my day',
    writing: 'Vesta is writing',
    lost: "Vesta couldn't hear that. Check your connection and try again.",

    of(time: VestaTime): string {
      switch (time) {
        case 'Morning':
          return 'This morning';
        case 'Afternoon':
          return 'This afternoon';
        case 'Dinner':
          return 'Around dinner';
        default:
          return 'After dinner';
      }
    },

    /** An hour in the light that suits the chat, for `of(time)`'s part of the day. */
    light(time: VestaTime): number {
      switch (time) {
        case 'Morning':
          return 7;
        case 'Afternoon':
          return 14;
        case 'Dinner':
          return 18;
        default:
          return 22;
      }
    },
  };
</script>

<script lang="ts">
  import { appState } from '../lib/state.svelte';
  import type { VestaDto } from '../lib/types';

  interface Props {
    vesta: VestaDto;
  }

  let { vesta }: Props = $props();

  let talked = $state(false);

  $effect(() => {
    const key = which(vesta.time);
    try {
      talked = localStorage.getItem(TALKED_KEY) === key;
    } catch {
      talked = false;
    }
  });
</script>

<!-- Vesta's place on Today. The server only sends Hello to people who have her, so nobody else ever gets this card. -->
<section class="card vesta-card {lightClass(VestaText.light(vesta.time))}" aria-labelledby="vesta-title">
  {#if appState.look !== 'Ocean'}
    <salus-scene plain="" aria-hidden="true"></salus-scene>
  {/if}
  <div class="stack" style="--gap:8px">
    <h2 class="title" id="vesta-title">{VestaText.name}</h2>
    <p class="vesta-hello">{talked ? VestaText.again : vesta.hello}</p>
    <a class="btn pill" href="/vesta">{VestaText.open}</a>
  </div>
  <img src="/art/vesta.webp" alt={VestaText.portrait} width="420" height="539" />
</section>
