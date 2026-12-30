import { tick } from 'svelte';

export interface NavigateOptions {
  replace?: boolean;
  /** Skip the leafy/wave page-turn animation (e.g. redirects). */
  noTransition?: boolean;
}

export type RouteName =
  | 'index'
  | 'welcome'
  | 'signin'
  | 'signup'
  | 'forgot'
  | 'reset-password'
  | 'quiz'
  | 'quiz-answers'
  | 'your-account'
  | 'delete-account'
  | 'today'
  | 'checkin'
  | 'checkin-eat'
  | 'checkin-unsure'
  | 'checkin-pull'
  | 'checkin-wave'
  | 'checkin-done'
  | 'insights'
  | 'week'
  | 'vesta'
  | 'glp-1'
  | 'go-tos'
  | 'help'
  | 'privacy'
  | 'support'
  | 'contact'
  | 'not-found';

export interface RouteDefinition {
  name: RouteName;
  layout: 'app' | 'plain';
  title: string;
}

export const ROUTES: Record<string, RouteDefinition> = {
  '/': { name: 'index', layout: 'plain', title: 'Salus' },
  '/welcome': { name: 'welcome', layout: 'plain', title: 'Welcome · Salus' },
  '/signin': { name: 'signin', layout: 'plain', title: 'Sign in · Salus' },
  '/signup': { name: 'signup', layout: 'plain', title: 'Create account · Salus' },
  '/forgot': { name: 'forgot', layout: 'plain', title: 'Forgot your password · Salus' },
  '/reset-password': { name: 'reset-password', layout: 'plain', title: 'Choose a new password · Salus' },
  '/quiz': { name: 'quiz', layout: 'plain', title: 'Quick quiz · Salus' },
  '/quiz-answers': { name: 'quiz-answers', layout: 'app', title: 'Your quiz answers · Salus' },
  '/your-account': { name: 'your-account', layout: 'plain', title: 'Your account · Salus' },
  '/delete-account': { name: 'delete-account', layout: 'plain', title: 'Delete your account · Salus' },
  '/today': { name: 'today', layout: 'app', title: 'Today · Salus' },
  '/checkin': { name: 'checkin', layout: 'app', title: 'Check in · Salus' },
  '/checkin/eat': { name: 'checkin-eat', layout: 'app', title: 'Check in · Salus' },
  '/checkin/unsure': { name: 'checkin-unsure', layout: 'app', title: 'Check in · Salus' },
  '/checkin/pull': { name: 'checkin-pull', layout: 'app', title: 'Check in · Salus' },
  '/checkin/wave': { name: 'checkin-wave', layout: 'app', title: 'Ride the wave · Salus' },
  '/checkin/done': { name: 'checkin-done', layout: 'app', title: 'Noticed · Salus' },
  '/insights': { name: 'insights', layout: 'app', title: 'Insights · Salus' },
  '/week': { name: 'week', layout: 'app', title: 'Your week · Salus' },
  '/vesta': { name: 'vesta', layout: 'app', title: 'Vesta · Salus' },
  '/glp-1': { name: 'glp-1', layout: 'app', title: 'With your medicine · Salus' },
  '/go-tos': { name: 'go-tos', layout: 'app', title: 'Your go-tos · Salus' },
  '/help': { name: 'help', layout: 'plain', title: 'Help & FAQ · Salus' },
  '/privacy': { name: 'privacy', layout: 'plain', title: 'Privacy policy · Salus' },
  '/support': { name: 'support', layout: 'plain', title: 'Find support · Salus' },
  '/contact': { name: 'contact', layout: 'plain', title: 'Contact Salus' },
  '/not-found': { name: 'not-found', layout: 'plain', title: 'Not found · Salus' },
};

const NOT_FOUND_ROUTE: RouteDefinition = ROUTES['/not-found'];

export function normalizePath(pathname: string): string {
  const clean = pathname.trim().toLowerCase();
  if (!clean || clean === '/') return '/';
  const withSlash = clean.startsWith('/') ? clean : `/${clean}`;
  return withSlash.endsWith('/') ? withSlash.slice(0, -1) : withSlash;
}

export function resolveRoute(pathname: string): RouteDefinition {
  return ROUTES[normalizePath(pathname)] ?? NOT_FOUND_ROUTE;
}

function resolveTargetUrl(to: string): URL {
  if (/^https?:\/\//i.test(to)) return new URL(to);
  const path = to.startsWith('/') || to.startsWith('?') || to.startsWith('#') ? to : `/${to}`;
  return new URL(path, window.location.origin);
}

class RouterStore {
  private _path = $state<string>(
    typeof window !== 'undefined' ? normalizePath(window.location.pathname) : '/'
  );
  private _search = $state<string>(typeof window !== 'undefined' ? window.location.search : '');
  private _hash = $state<string>(typeof window !== 'undefined' ? window.location.hash : '');
  private _initialized = false;

  get currentPath(): string {
    return this._path;
  }

  get search(): string {
    return this._search;
  }

  get searchParams(): URLSearchParams {
    return new URLSearchParams(this._search);
  }

  get hash(): string {
    return this._hash;
  }

  get route(): RouteDefinition {
    return resolveRoute(this._path);
  }

  /** Sets `document.title` for pages with dynamic titles (e.g. Account sign-in vs sign-up). */
  setTitle(title: string): void {
    if (typeof document !== 'undefined') {
      document.title = title;
    }
  }

  /** Navigate via the History API, firing `salusGarden.turnPage` before the DOM swaps. */
  navigate(to: string, opts: NavigateOptions = {}): void {
    if (typeof window === 'undefined') return;
    const url = resolveTargetUrl(to);

    if (url.origin !== window.location.origin || url.pathname.startsWith('/api/')) {
      window.location.assign(url.href);
      return;
    }

    const nextPath = normalizePath(url.pathname);
    const nextSearch = url.search;
    const nextHash = url.hash;
    const sameLocation =
      nextPath === this._path && nextSearch === this._search && nextHash === this._hash;

    if (!sameLocation && !opts.noTransition) {
      try {
        window.salusGarden?.turnPage(url.href);
      } catch {
        // decoration only
      }
    }

    const relative = `${url.pathname}${nextSearch}${nextHash}`;
    if (opts.replace) {
      window.history.replaceState(null, '', relative);
    } else if (!sameLocation) {
      window.history.pushState(null, '', relative);
    }

    this.commitLocation(nextPath, nextSearch, nextHash, !sameLocation);
  }

  /** Installs popstate and delegated `<a href>` click interception once. */
  init(): () => void {
    if (typeof window === 'undefined' || this._initialized) return () => {};
    this._initialized = true;
    document.title = this.route.title;

    const onPopState = () => {
      const nextPath = normalizePath(window.location.pathname);
      const nextSearch = window.location.search;
      const nextHash = window.location.hash;
      this.commitLocation(nextPath, nextSearch, nextHash, true);
    };

    const onClick = (e: MouseEvent) => {
      if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) {
        return;
      }
      const target = e.target as Element | null;
      const anchor = target?.closest?.('a[href]') as HTMLAnchorElement | null;
      if (!anchor) return;
      if (anchor.hasAttribute('download')) return;
      const linkTarget = anchor.getAttribute('target');
      if (linkTarget && linkTarget !== '_self') return;
      const rawHref = anchor.getAttribute('href');
      if (!rawHref) return;
      if (/^(mailto:|tel:|javascript:|data:|blob:)/i.test(rawHref)) return;
      if (rawHref.startsWith('#')) return;

      let url: URL;
      try {
        url = new URL(anchor.href, window.location.href);
      } catch {
        return;
      }
      if (url.origin !== window.location.origin) return;
      if (url.pathname.startsWith('/api/')) return;

      e.preventDefault();
      this.navigate(`${url.pathname}${url.search}${url.hash}`);
    };

    window.addEventListener('popstate', onPopState);
    document.addEventListener('click', onClick);

    return () => {
      this._initialized = false;
      window.removeEventListener('popstate', onPopState);
      document.removeEventListener('click', onClick);
    };
  }

  private commitLocation(path: string, search: string, hash: string, shouldFocus: boolean): void {
    this._path = path;
    this._search = search;
    this._hash = hash;
    const def = resolveRoute(path);
    document.title = def.title;

    if (!shouldFocus) return;
    void tick().then(() => {
      if (!hash) window.scrollTo(0, 0);
      requestAnimationFrame(() => {
        const heading = document.querySelector<HTMLElement>('h1');
        if (!heading) return;
        if (!heading.hasAttribute('tabindex')) heading.setAttribute('tabindex', '-1');
        heading.focus({ preventScroll: true });
      });
    });
  }
}

export const router = new RouterStore();

export function navigate(to: string, opts?: NavigateOptions): void {
  router.navigate(to, opts);
}

export function setTitle(title: string): void {
  router.setTitle(title);
}

export function isActivePath(href: string): boolean {
  const target = normalizePath(href);
  const current = router.currentPath;
  return current === target || (target !== '/' && current.startsWith(`${target}/`));
}
