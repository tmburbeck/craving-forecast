import type {
  AboutMeDto,
  AsksDto,
  AuthRequest,
  ChangePasswordRequest,
  CheckInRequest,
  CheckoutRequest,
  Comfort,
  ComfortRequest,
  ContactRequest,
  ContextRequest,
  DailyTipDto,
  DeleteAccountRequest,
  FollowUpAnswer,
  FollowUpRequest,
  ForecastDto,
  ForgotPasswordRequest,
  FullnessRequest,
  GlpStage,
  GlpStageRequest,
  GoTosRequest,
  HelpedRequest,
  HungerRequest,
  KeepAnswersRequest,
  LookRequest,
  LoopRequest,
  MeResponse,
  MealHoursRequest,
  NotificationsRequest,
  OnboardingRequest,
  OnboardingResponse,
  PhysicalHunger,
  PushPublicKeyResponse,
  PushSubscriptionRequest,
  PushTestResponse,
  PushUnsubscribeRequest,
  ResetPasswordRequest,
  SalusLook,
  StoryDto,
  TimeZoneRequest,
  TryRequest,
  VestaChatDto,
  VestaTypedRequest,
} from './types';

/** The API said the session is gone; the app sends the person to sign in. */
export class SignedOutError extends Error {
  constructor() {
    super('Not signed in.');
    this.name = 'SignedOutError';
  }
}

const TOO_MANY = 'Too many attempts. Wait a minute and try again.';
const LOCKED_OUT =
  'Too many wrong passwords, so this account is locked for 15 minutes to keep it safe. Try again after that.';

/** Extracts validation problem messages or `detail` from an error response. */
async function problemAsync(res: Response): Promise<string | null> {
  try {
    const text = await res.text();
    if (!text) return null;
    const doc = JSON.parse(text) as { errors?: Record<string, unknown>; detail?: unknown };
    if (doc && typeof doc.errors === 'object' && doc.errors !== null) {
      const seen = new Set<string>();
      const messages: string[] = [];
      for (const val of Object.values(doc.errors)) {
        if (Array.isArray(val)) {
          for (const item of val) {
            if (typeof item === 'string' && item.trim() && !seen.has(item)) {
              seen.add(item);
              messages.push(item);
            }
          }
        }
      }
      if (messages.length > 0) return messages.join(' ');
    }
    return typeof doc?.detail === 'string' ? doc.detail : null;
  } catch {
    return null;
  }
}

function reqFetch(url: string, init: RequestInit = {}): Promise<Response> {
  return fetch(url, {
    credentials: 'same-origin',
    ...init,
  });
}

function jsonFetch(method: string, url: string, body?: unknown): Promise<Response> {
  const headers: Record<string, string> = {};
  const init: RequestInit = { method, headers };
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
    init.body = JSON.stringify(body);
  }
  return reqFetch(url, init);
}

function check(res: Response): void {
  if (res.status === 401) throw new SignedOutError();
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
}

async function readJson<T>(res: Response): Promise<T> {
  check(res);
  return (await res.json()) as T;
}

async function getJson<T>(url: string): Promise<T> {
  return readJson<T>(await reqFetch(url));
}

async function sendJson<T>(method: string, url: string, body?: unknown): Promise<T> {
  return readJson<T>(await jsonFetch(method, url, body));
}

export const api = {
  // ---------- Public ----------

  async getDailyTip(date?: string): Promise<DailyTipDto> {
    const qs = date ? `?date=${encodeURIComponent(date)}` : '';
    return getJson<DailyTipDto>(`/api/daily-tip${qs}`);
  },

  // ---------- Accounts ----------

  /** Returns `null` on success, otherwise an error message to show. */
  async signIn(email: string, password: string): Promise<string | null> {
    const body: AuthRequest = { email, password };
    const res = await jsonFetch('POST', '/api/auth/login?useCookies=true', body);
    if (res.status === 401) {
      return (await problemAsync(res)) === 'LockedOut'
        ? LOCKED_OUT
        : "That email and password don't match.";
    }
    if (res.status === 429) return TOO_MANY;
    return res.ok ? null : (await problemAsync(res)) ?? "Couldn't sign in.";
  },

  /** Returns `null` on success (and signed in), otherwise an error message to show. */
  async register(email: string, password: string): Promise<string | null> {
    const body: AuthRequest = { email, password };
    const res = await jsonFetch('POST', '/api/auth/register', body);
    if (res.status === 429) return TOO_MANY;
    if (!res.ok) return (await problemAsync(res)) ?? "Couldn't create the account.";
    return api.signIn(email, password);
  },

  /** Always succeeds from the user's point of view: never reveals whether the account exists. */
  async requestPasswordReset(email: string): Promise<string | null> {
    const body: ForgotPasswordRequest = { email };
    const res = await jsonFetch('POST', '/api/auth/forgot', body);
    if (res.status === 429) return TOO_MANY;
    return res.ok ? null : (await problemAsync(res)) ?? 'Something went wrong. Please try again later.';
  },

  async resetPassword(email: string, code: string, newPassword: string): Promise<string | null> {
    const body: ResetPasswordRequest = { email, code, newPassword };
    const res = await jsonFetch('POST', '/api/auth/reset', body);
    if (res.status === 429) return TOO_MANY;
    return res.ok ? null : (await problemAsync(res)) ?? "Couldn't change the password.";
  },

  async signOut(): Promise<void> {
    const res = await reqFetch('/api/auth/logout', { method: 'POST' });
    if (res.status !== 401 && !res.ok) throw new Error(`HTTP ${res.status}`);
  },

  /** Sends a contact-form message. Returns `null` when sent, or what went wrong. */
  async sendContact(email: string, message: string, website?: string | null): Promise<string | null> {
    const body: ContactRequest = { email, message, website: website ?? null };
    const res = await jsonFetch('POST', '/api/contact', body);
    if (res.status === 429) return "You've sent a few messages already. Please try again in an hour.";
    return res.ok ? null : (await problemAsync(res)) ?? "Your message couldn't be sent. Please try again later.";
  },

  /** Deletes the account for good. Returns `null` when done, or what went wrong. */
  async deleteAccount(password: string): Promise<string | null> {
    const body: DeleteAccountRequest = { password };
    const res = await jsonFetch('POST', '/api/me/delete', body);
    if (res.status === 401) throw new SignedOutError();
    if (res.status === 429) return TOO_MANY;
    return res.ok ? null : (await problemAsync(res)) ?? "Couldn't delete the account. Please try again.";
  },

  /** Returns `null` when changed (staying signed in), otherwise an error message. */
  async changePassword(currentPassword: string, newPassword: string): Promise<string | null> {
    const body: ChangePasswordRequest = { currentPassword, newPassword };
    const res = await jsonFetch('POST', '/api/me/password', body);
    if (res.status === 401) throw new SignedOutError();
    if (res.status === 429) return TOO_MANY;
    return res.ok ? null : (await problemAsync(res)) ?? "Couldn't change the password. Please try again.";
  },

  /** Returns `null` when nobody is signed in. */
  async getMe(): Promise<MeResponse | null> {
    const res = await reqFetch('/api/me');
    if (res.status === 401) return null;
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    return (await res.json()) as MeResponse;
  },

  // ---------- Signed-in forecast ----------

  createProfile(r: OnboardingRequest): Promise<OnboardingResponse> {
    return sendJson<OnboardingResponse>('POST', '/api/me/profile', r);
  },

  getAboutMe(): Promise<AboutMeDto> {
    return getJson<AboutMeDto>('/api/me/profile');
  },

  changeProfile(r: OnboardingRequest): Promise<ForecastDto> {
    return sendJson<ForecastDto>('PUT', '/api/me/profile', r);
  },

  setTimeZone(timeZoneId: string): Promise<ForecastDto> {
    const body: TimeZoneRequest = { timeZoneId };
    return sendJson<ForecastDto>('PUT', '/api/me/time-zone', body);
  },

  saveGoTos(r: GoTosRequest): Promise<ForecastDto> {
    return sendJson<ForecastDto>('PUT', '/api/me/go-tos', r);
  },

  chooseNotifications(r: NotificationsRequest): Promise<AsksDto> {
    return sendJson<AsksDto>('PUT', '/api/me/notifications', r);
  },

  getForecast(): Promise<ForecastDto> {
    return getJson<ForecastDto>('/api/me/forecast');
  },

  getWeek(): Promise<StoryDto> {
    return getJson<StoryDto>('/api/me/week');
  },

  tryExperiment(yes: boolean): Promise<StoryDto> {
    const body: TryRequest = { try: yes };
    return sendJson<StoryDto>('PUT', '/api/me/week/experiment', body);
  },

  putContext(dateYmd: string, r: ContextRequest): Promise<ForecastDto> {
    return sendJson<ForecastDto>('PUT', `/api/me/context/${encodeURIComponent(dateYmd)}`, r);
  },

  checkIn(r: CheckInRequest): Promise<ForecastDto> {
    return sendJson<ForecastDto>('POST', '/api/me/checkins', r);
  },

  checkout(r: CheckoutRequest): Promise<ForecastDto> {
    return sendJson<ForecastDto>('POST', '/api/me/checkout', r);
  },

  // ---------- Answers kept only with permission ----------

  async getAsks(): Promise<AsksDto | null> {
    const res = await reqFetch('/api/me/asks');
    if (res.status === 401) throw new SignedOutError();
    return res.ok ? ((await res.json()) as AsksDto) : null;
  },

  keepAnswers(keep: boolean): Promise<AsksDto> {
    const body: KeepAnswersRequest = { keep };
    return sendJson<AsksDto>('PUT', '/api/me/keep-answers', body);
  },

  saveHunger(answer: PhysicalHunger): Promise<AsksDto> {
    const body: HungerRequest = { answer };
    return sendJson<AsksDto>('POST', '/api/me/hunger', body);
  },

  saveLoop(r: LoopRequest): Promise<AsksDto> {
    return sendJson<AsksDto>('POST', '/api/me/loops', r);
  },

  saveFollowUp(loopId: string, answer: FollowUpAnswer): Promise<AsksDto> {
    const body: FollowUpRequest = { answer };
    return sendJson<AsksDto>('POST', `/api/me/loops/${encodeURIComponent(loopId)}/follow-up`, body);
  },

  saveHelped(loopId: string, r: HelpedRequest): Promise<AsksDto> {
    return sendJson<AsksDto>('POST', `/api/me/loops/${encodeURIComponent(loopId)}/helped`, r);
  },

  saveFullness(r: FullnessRequest): Promise<AsksDto> {
    return sendJson<AsksDto>('POST', '/api/me/fullness', r);
  },

  // ---------- Vesta ----------

  async getVesta(): Promise<VestaChatDto | null> {
    const res = await reqFetch('/api/me/vesta');
    if (res.status === 403 || res.status === 404) return null;
    return readJson<VestaChatDto>(res);
  },

  tellVesta(r: VestaTypedRequest): Promise<VestaChatDto> {
    return sendJson<VestaChatDto>('POST', '/api/me/vesta/typed', r);
  },

  pickLook(look: SalusLook): Promise<AsksDto> {
    const body: LookRequest = { look };
    return sendJson<AsksDto>('PUT', '/api/me/look', body);
  },

  // ---------- GLP-1 mode ----------

  setGlp(stage: GlpStage): Promise<AsksDto> {
    const body: GlpStageRequest = { stage };
    return sendJson<AsksDto>('PUT', '/api/me/glp', body);
  },

  turnOffGlp(): Promise<AsksDto> {
    return sendJson<AsksDto>('DELETE', '/api/me/glp');
  },

  setMeals(hours: number[]): Promise<AsksDto> {
    const body: MealHoursRequest = { hours };
    return sendJson<AsksDto>('PUT', '/api/me/glp/meals', body);
  },

  saveComfort(answer: Comfort): Promise<AsksDto> {
    const body: ComfortRequest = { answer };
    return sendJson<AsksDto>('POST', '/api/me/glp/comfort', body);
  },

  glpSame(): Promise<AsksDto> {
    return sendJson<AsksDto>('POST', '/api/me/glp/same');
  },

  // ---------- Notifications ----------

  async getPushPublicKey(): Promise<string> {
    return (await getJson<PushPublicKeyResponse>('/api/push/public-key')).publicKey;
  },

  async subscribePush(r: PushSubscriptionRequest): Promise<void> {
    check(await jsonFetch('POST', '/api/me/push/subscriptions', r));
  },

  async unsubscribePush(endpoint: string): Promise<void> {
    const body: PushUnsubscribeRequest = { endpoint };
    check(await jsonFetch('POST', '/api/me/push/unsubscribe', body));
  },

  async sendTestPush(): Promise<number> {
    return (await sendJson<PushTestResponse>('POST', '/api/me/push/test')).sent;
  },
};
