import { api, SignedOutError } from './api';
import {
  AnswersText,
  Cues,
  FullnessText,
  GlpText,
  Helping,
  HelpText,
  localDateKey,
  LoopText,
  Replies,
  sendsHeadsUp,
  SleepText,
  TimeZones,
} from './presentation';
import type {
  AsksDto,
  BodyFeeling,
  CheckoutDto,
  Comfort,
  Cue,
  DayPart,
  FollowUpAnswer,
  FollowUpDto,
  ForecastDto,
  GlpStage,
  HelpedRequest,
  LoopChoice,
  MealMoment,
  MeResponse,
  Mood,
  NotificationsRequest,
  OnboardingRequest,
  PhysicalHunger,
  SalusLook,
  SleepQuality,
} from './types';

function readInitialLook(): SalusLook {
  if (typeof window === 'undefined') return 'Garden';
  const raw = window.salusGarden?.look?.();
  return raw?.toLowerCase() === 'ocean' ? 'Ocean' : 'Garden';
}

class AppStateStore {
  me = $state<MeResponse | null>(null);
  forecast = $state<ForecastDto | null>(null);
  private _asks = $state<AsksDto | null>(null);
  look = $state<SalusLook>(readInitialLook());

  /** The pull someone gave on the way to the wave, so their choice can be kept with it. */
  waveLevel = $state<number | null>(null);

  /** True once the choice after the wave is kept, so the last screen can say what comes next. */
  choiceKept = $state(false);

  /** The last confirmation to show on Today ("Thanks. Forecast updated."). */
  notice = $state<string | null>(null);

  /** What someone said helped before, for the end of the check-in that fits it. */
  helpedBefore = $state<string | null>(null);

  /** The craving whose follow-up just went well, so Today can ask what helped. */
  wentWell = $state<FollowUpDto | null>(null);

  /** True between the two halves of the evening checkout: cravings answered, body feeling next. */
  checkoutBody = $state(false);

  /** The comfort answer just given, so its reply can stay on screen until leaving the page. */
  comfortGiven = $state<Comfort | null>(null);

  private _askedAt: number | null = null;
  private _loadedOn: string | null = null;

  get asks(): AsksDto | null {
    return this._asks;
  }

  private setAsks(value: AsksDto | null): void {
    this._asks = value;
    if (value !== null) {
      this.wear(value.look ?? 'Garden');
    }
  }

  private wear(nextLook: SalusLook): void {
    if (nextLook === this.look) return;
    this.look = nextLook;
    try {
      window.salusGarden?.wear(nextLook.toLowerCase());
    } catch {
      // decorative only
    }
  }

  /** The day has changed on this device since the forecast was fetched. */
  get isStale(): boolean {
    return this._loadedOn !== null && this._loadedOn !== localDateKey();
  }

  get keepsAnswers(): boolean {
    return this._asks?.keepAnswers === true;
  }

  get isToday(): boolean {
    return this.forecast !== null && this.forecast.date === localDateKey();
  }

  /** The web app has no health data, so it asks once a day unless sleep is already recorded. */
  get needsSleepTap(): boolean {
    if (!this.isToday || !this.forecast || this.forecast.sleep) return false;
    return new Date().getHours() >= SleepText.askFromOn(this.forecast);
  }

  /** False when someone turned heads-ups off or paused them past the next one. */
  get sendsNextNudge(): boolean {
    const next = this.forecast?.nextNudge;
    if (!next) return false;
    return sendsHeadsUp(this._asks?.notifications, next.sendAt);
  }

  async pickLook(look: SalusLook): Promise<void> {
    this.setAsks(await api.pickLook(look));
  }

  async refreshMe(): Promise<MeResponse | null> {
    this.me = await api.getMe();
    return this.me;
  }

  async load(): Promise<void> {
    const fetched = await api.getForecast();
    this.forecast = await this.followDeviceTimeZone(fetched);
    this._loadedOn = localDateKey();
    await this.refreshAsks();
  }

  /** After a flight, the account moves to the time zone this device is in. */
  async followDeviceTimeZone(forecast: ForecastDto): Promise<ForecastDto> {
    const deviceZone = TimeZones.localId();
    const here = TimeZones.moveTo(forecast.timeZoneId, deviceZone);
    if (!here) return forecast;
    try {
      const moved = await api.setTimeZone(here);
      if (forecast.timeZoneId && TimeZones.clockDiffers(forecast.timeZoneId, deviceZone)) {
        this.notice = AnswersText.newZone(here);
      }
      return moved;
    } catch (e) {
      if (e instanceof SignedOutError) throw e;
      return forecast;
    }
  }

  async saveAnswers(answers: OnboardingRequest): Promise<void> {
    this.forecast = await api.changeProfile(answers);
    this.notice = AnswersText.saved;
    this._askedAt = null;
  }

  async saveGoTos(foods: string[], activities: string[]): Promise<void> {
    this.forecast = await api.saveGoTos({ foods, activities });
  }

  async chooseNotifications(change: NotificationsRequest): Promise<void> {
    this.setAsks(await api.chooseNotifications(change));
  }

  /** These questions are extras, so a failure here never holds up the forecast. */
  async refreshAsks(force: boolean = false): Promise<void> {
    const now = Date.now();
    if (!force && this._askedAt !== null && now - this._askedAt < 30_000) return;
    const before = this._asks;
    try {
      const next = await api.getAsks();
      this._askedAt = Date.now();
      if (this._asks !== before) return;
      this.setAsks(next);
    } catch (e) {
      if (e instanceof SignedOutError) throw e;
    }
  }

  async keepAnswers(keep: boolean): Promise<void> {
    this.setAsks(await api.keepAnswers(keep));
    this.choiceKept = false;
  }

  /** Keeps the hunger answer if allowed; runs in the background so nobody hungry waits. */
  noteHunger(answer: PhysicalHunger): void {
    void this.quietly(() => api.saveHunger(answer));
  }

  noteChoice(choice: LoopChoice): void {
    const level = this.waveLevel;
    this.waveLevel = null;
    this.choiceKept = false;
    this.helpedBefore = HelpText.before(choice, this._asks?.helping);
    void this.quietly(
      () => api.saveLoop({ choice, level }),
      () => {
        this.choiceKept = true;
      }
    );
  }

  async followUp(ask: FollowUpDto, answer: FollowUpAnswer): Promise<void> {
    this.setAsks(await api.saveFollowUp(ask.loopId, answer));
    this.notice = LoopText.thanks(answer);
    this.wentWell = Helping.asks(answer) ? ask : null;
  }

  /** `what = null` skips the question. */
  async helped(ask: FollowUpDto, what: HelpedRequest | null): Promise<void> {
    if (what !== null) {
      this.setAsks(await api.saveHelped(ask.loopId, what));
    }
    this.wentWell = null;
    if (what === null) this.notice = null;
  }

  /** Someone who hasn't agreed to keep answers can still use the scale: reply comes, nothing is sent. */
  async fullness(moment: MealMoment, feeling: BodyFeeling): Promise<string | null> {
    if (this.keepsAnswers) {
      this.setAsks(await api.saveFullness({ moment, feeling }));
    }
    const glp = this._asks?.glp;
    const quiet = glp?.quietHunger
      ? glp.stage === 'Stopped'
        ? GlpText.returningHint
        : GlpText.quietHint
      : null;
    const reply = FullnessText.reply(feeling, quiet);
    if (moment !== 'Anytime') this.notice = reply;
    if (moment === 'EndOfDay') this.checkoutBody = false;
    return reply;
  }

  /** `parts = null` skips tonight's checkout; `[]` means hardly any. */
  async checkout(ask: CheckoutDto, parts: DayPart[] | null): Promise<void> {
    this.forecast = await api.checkout({
      date: ask.date,
      parts: parts === null ? null : [...parts],
      passed: parts === null,
    });
    if (this._asks) {
      this.setAsks({ ...this._asks, checkout: null });
    }
    this.checkoutBody = parts !== null;
    this.notice = null;
  }

  /** Turns GLP-1 mode on or changes its stage; `null` turns it off and erases it. */
  async setGlp(stage: GlpStage | null): Promise<void> {
    this.setAsks(stage !== null ? await api.setGlp(stage) : await api.turnOffGlp());
    this.comfortGiven = null;
    try {
      this.forecast = await api.getForecast();
    } catch (e) {
      if (e instanceof SignedOutError) throw e;
    }
  }

  async setMeals(hours: number[]): Promise<void> {
    this.setAsks(await api.setMeals(hours));
  }

  async glpSame(): Promise<void> {
    this.setAsks(await api.glpSame());
    this.notice = 'Noticed. Thanks.';
  }

  async comfort(answer: Comfort): Promise<void> {
    this.setAsks(await api.saveComfort(answer));
    this.comfortGiven = answer === 'Passed' ? null : answer;
  }

  private async quietly(save: () => Promise<AsksDto>, then?: () => void): Promise<void> {
    if (!this.keepsAnswers) return;
    try {
      this.setAsks(await save());
      then?.();
    } catch {
      // an extra answer that didn't arrive; the person's day goes on
    }
  }

  seed(me: MeResponse, forecast: ForecastDto): void {
    this.me = me;
    this.forecast = forecast;
    this._loadedOn = localDateKey();
    this.setAsks({ keepAnswers: null, followUp: null });
  }

  reset(): void {
    this.me = null;
    this.forecast = null;
    this.checkoutBody = false;
    this.setAsks(null);
    this.wear('Garden');
    this._askedAt = null;
    this._loadedOn = null;
    this.waveLevel = null;
    this.helpedBefore = null;
    this.wentWell = null;
    this.choiceKept = false;
    this.comfortGiven = null;
    this.notice = null;
  }

  async setSleep(q: SleepQuality): Promise<void> {
    this.forecast = await api.putContext(localDateKey(), {
      sleep: q,
      backToBackMeetings: null,
      activity: null,
    });
    this.notice = Replies.sleep(q);
  }

  async checkIn(level: number, cues: Cue[], mood: Mood | null): Promise<void> {
    this.choiceKept = false;
    this.forecast = await api.checkIn({
      level,
      context: Cues.context(cues, mood, new Date().getHours()),
      at: null,
      cues: [...cues],
      mood: this.keepsAnswers ? mood : null,
    });
    this.notice = null;
  }
}

export const appState = new AppStateStore();
