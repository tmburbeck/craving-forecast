/// <reference types="vite/client" />
/// <reference types="svelte" />
import type { HTMLAttributes } from 'svelte/elements';

export interface SalusGardenGlobal {
  look(): string | null;
  wear(name: string): void;
  turnPage(target: string): void;
  blowAway(host: HTMLElement, picked: number): Promise<void>;
  letGo(host: HTMLElement): Promise<void>;
  onReturn(target: (() => void | Promise<void>) | null): void;
  toEnd(el: HTMLElement | null): void;
  still(): boolean;
}

declare global {
  interface Window {
    salusGarden?: SalusGardenGlobal;
  }
}

type PresenceAttr = '' | boolean | undefined;

declare module 'svelte/elements' {
  interface SvelteHTMLElements {
    'leaf-border': HTMLAttributes<HTMLElement>;
    'answer-art': HTMLAttributes<HTMLElement> & {
      clouds?: PresenceAttr;
    };
    'day-drag': HTMLAttributes<HTMLElement>;
    'flower-drag': HTMLAttributes<HTMLElement>;
    'craving-flower': HTMLAttributes<HTMLElement> & {
      level?: number | string;
    };
    'salus-scene': HTMLAttributes<HTMLElement> & {
      hour?: number | string;
      along?: number | string;
      ridge?: string;
      far?: number | string;
      sun?: string;
      sunless?: PresenceAttr;
      plants?: PresenceAttr;
      plain?: PresenceAttr;
      blur?: number | string;
      zoom?: number | string;
      water?: number | string;
      breathing?: PresenceAttr;
      'lends-sky'?: PresenceAttr;
      scrolls?: PresenceAttr;
    };
  }
}
