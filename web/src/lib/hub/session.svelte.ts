import { api, HubError, onSignInNeeded } from './api';
import type { SessionInfo } from './types';

/** What the sign-in sheet says when a change was refused for want of a sign-in. */
const ENDED = 'Your sign-in has ended. Sign in again to finish this change.';
const NEEDED = 'Sign in to make this change.';

/**
 * Who is signed in on this browser (decision 0015). Screens load it at start; signing in or out,
 * setting up and resetting a password keep it current.
 *
 * A request the hub refuses for want of a sign-in (401) opens the sign-in sheet over the current
 * screen. Once someone signs in, the request is sent again, so the change being made goes through
 * instead of being lost.
 */
class Session {
  /** The hub's answer; null until it has answered. */
  info = $state<SessionInfo | null>(null);
  /** The sign-in sheet is open, and what it says. */
  asking = $state<{ reason: string } | null>(null);
  /** The name last signed in with here, to fill in when signing in again. Kept in memory only. */
  lastName = $state('');

  #waiting: ((signedIn: boolean) => void)[] = [];
  #loading: Promise<SessionInfo> | null = null;

  get signedIn(): boolean {
    return this.info?.signedIn ?? false;
  }

  get name(): string | undefined {
    return this.info?.account?.name;
  }

  /** The lamps need a sign-in to be seen at all, and nobody is signed in. */
  get locked(): boolean {
    return this.info !== null && !this.info.signedIn && !this.info.lightControlOpen;
  }

  /** Ask the hub (once at a time). Throws HubError when it can't be reached. */
  load(): Promise<SessionInfo> {
    this.#loading ??= api
      .session()
      .then((info) => (this.info = info))
      .finally(() => (this.#loading = null));
    return this.#loading;
  }

  async signIn(name: string, password: string): Promise<void> {
    this.#start(await api.signIn(name, password));
  }

  async setUp(code: string, name: string, password: string): Promise<void> {
    this.#start(await api.setUp(code, name, password));
  }

  async resetPassword(name: string, code: string, password: string): Promise<void> {
    this.#start(await api.resetPassword(name, code, password));
  }

  /** Resolves to the hub's sentence about where the code went. */
  async askForResetCode(name: string): Promise<string> {
    return (await api.askForResetCode(name)).detail;
  }

  async signOut(): Promise<void> {
    await api.signOut();
    this.#ended();
    this.lastName = '';
  }

  /**
   * Open the sign-in sheet. Resolves true once someone signs in (here or on the sign-in page),
   * false when the sheet is closed without signing in. Asked twice, the sheet opens once.
   */
  requestSignIn(reason?: string): Promise<boolean> {
    const wasSignedIn = this.signedIn;
    this.#ended();
    this.asking ??= { reason: reason ?? (wasSignedIn ? ENDED : NEEDED) };
    return new Promise((resolve) => this.#waiting.push(resolve));
  }

  /** The sheet was closed without signing in. */
  dismiss(): void {
    this.asking = null;
    this.#settle(false);
  }

  #start(info: SessionInfo): void {
    this.info = info;
    if (info.account) this.lastName = info.account.name;
    this.asking = null;
    this.#settle(true);
  }

  #ended(): void {
    if (this.info?.account) this.lastName = this.info.account.name;
    if (this.info) this.info = { ...this.info, signedIn: false, account: null, sessionId: null };
  }

  #settle(signedIn: boolean): void {
    const waiting = this.#waiting;
    this.#waiting = [];
    for (const resolve of waiting) resolve(signedIn);
  }
}

/** This browser's session. */
export const session = new Session();

onSignInNeeded(() => session.requestSignIn());

/** The sentence to show for a sign-in, setup or reset that failed, by field ("" for the form). */
export function signInError(error: unknown): { field: string; message: string } {
  if (!(error instanceof HubError)) return { field: '', message: String(error) };
  if (error.status === 0) return { field: '', message: `${error.message}. Is it running?` };
  const errors = error.problem?.errors ?? {};
  const [field] = Object.keys(errors);
  if (field) return { field, message: errors[field]?.[0] ?? error.explanation };
  return { field: '', message: error.explanation };
}
