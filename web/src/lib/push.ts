import { api } from './api';
import type { PushSubscriptionRequest } from './types';

export interface PushStatus {
  supported: boolean;
  ios: boolean;
  installed: boolean;
  permission: string;
  subscribed: boolean;
  /** iPhones and iPads only allow web notifications from Salus once it's on the Home Screen. */
  needsHomeScreen: boolean;
  blocked: boolean;
  canAsk: boolean;
}

interface RawPushStatus {
  supported: boolean;
  ios: boolean;
  installed: boolean;
  permission: string;
  subscribed: boolean;
}

interface PushJsModule {
  status(): Promise<RawPushStatus>;
  enable(publicKey: string): Promise<PushSubscriptionRequest | null>;
  current(): Promise<PushSubscriptionRequest | null>;
  disable(): Promise<string | null>;
}

function hydrateStatus(raw: RawPushStatus): PushStatus {
  const needsHomeScreen = raw.ios && !raw.installed;
  const blocked = raw.permission === 'denied';
  const canAsk = raw.supported && !needsHomeScreen && !blocked && !raw.subscribed;
  return { ...raw, needsHomeScreen, blocked, canAsk };
}

class PushService {
  private _module: Promise<PushJsModule> | null = null;
  private _publicKey: string | null = null;
  private _on = false;
  private _listeners = new Set<(on: boolean) => void>();

  /** Whether this browser gets notifications, as last checked. */
  get on(): boolean {
    return this._on;
  }

  subscribe(listener: (on: boolean) => void): () => void {
    this._listeners.add(listener);
    return () => this._listeners.delete(listener);
  }

  private setOn(next: boolean): void {
    if (next === this._on) return;
    this._on = next;
    for (const fn of this._listeners) fn(next);
  }

  private loadModule(): Promise<PushJsModule> {
    if (!this._module) {
      const url: string = '/js/push.js';
      this._module = import(/* @vite-ignore */ url) as Promise<PushJsModule>;
    }
    return this._module;
  }

  async status(): Promise<PushStatus> {
    const mod = await this.loadModule();
    const status = hydrateStatus(await mod.status());
    this.setOn(status.subscribed && !status.blocked);
    return status;
  }

  /**
   * Fetches the server's key ahead of time so Safari's permission prompt fires
   * synchronously on the user's tap without waiting on the network first.
   */
  async prepare(): Promise<void> {
    await this.loadModule();
    this._publicKey ??= await api.getPushPublicKey();
  }

  /** Returns `true` when notifications are now on. */
  async enable(): Promise<boolean> {
    const mod = await this.loadModule();
    const key = (this._publicKey ??= await api.getPushPublicKey());
    const sub = await mod.enable(key);
    if (!sub) return false;
    await api.subscribePush(sub);
    this.setOn(true);
    return true;
  }

  /** After signing in: if this browser already allows notifications, attach it to the new account. */
  async reattach(): Promise<void> {
    try {
      const mod = await this.loadModule();
      const sub = await mod.current();
      if (sub) await api.subscribePush(sub);
    } catch {
      // not available here, or the server didn't answer; signing in goes on
    }
  }

  async disable(): Promise<void> {
    const mod = await this.loadModule();
    const endpoint = await mod.disable();
    if (endpoint) await api.unsubscribePush(endpoint);
    this.setOn(false);
  }

  sendTest(): Promise<number> {
    return api.sendTestPush();
  }
}

export const push = new PushService();
