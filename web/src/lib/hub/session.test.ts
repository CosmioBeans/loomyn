import { afterEach, describe, expect, it, vi } from 'vitest';
import { api, HubError } from './api';
import { session, signInError } from './session.svelte';
import type { SessionInfo } from './types';

const signedIn: SessionInfo = {
  signedIn: true,
  setupNeeded: false,
  lightControlOpen: true,
  account: { id: 'alex', name: 'Alex', created: '2026-12-03T10:00:00Z', passwordChanged: null },
  sessionId: 's1'
};

describe('session', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    session.dismiss();
    session.info = null;
    session.lastName = '';
  });

  it('opens the sign-in sheet once for many refused requests, and lets them all go on', async () => {
    session.info = signedIn;
    const first = session.requestSignIn();
    const second = session.requestSignIn('Another reason');
    expect(session.signedIn).toBe(false);
    expect(session.asking?.reason).toBe(
      'Your sign-in has ended. Sign in again to finish this change.'
    );
    expect(session.lastName).toBe('Alex');

    vi.spyOn(api, 'signIn').mockResolvedValue(signedIn);
    await session.signIn('Alex', 'lights');
    await expect(first).resolves.toBe(true);
    await expect(second).resolves.toBe(true);
    expect(session.asking).toBeNull();
    expect(session.name).toBe('Alex');
  });

  it('gives up the waiting requests when the sheet is closed', async () => {
    const waiting = session.requestSignIn('Sign in to edit rooms and lamps.');
    expect(session.asking?.reason).toBe('Sign in to edit rooms and lamps.');
    session.dismiss();
    await expect(waiting).resolves.toBe(false);
    expect(session.asking).toBeNull();
  });

  it('is locked only when the lamps need a sign-in and nobody is signed in', () => {
    session.info = { ...signedIn, signedIn: false, account: null, lightControlOpen: false };
    expect(session.locked).toBe(true);
    session.info = { ...signedIn, lightControlOpen: false };
    expect(session.locked).toBe(false);
    session.info = { ...signedIn, signedIn: false, account: null };
    expect(session.locked).toBe(false);
  });

  it('forgets the name on signing out', async () => {
    session.info = signedIn;
    vi.spyOn(api, 'signOut').mockResolvedValue(undefined);
    await session.signOut();
    expect(session.signedIn).toBe(false);
    expect(session.lastName).toBe('');
  });
});

describe('signInError', () => {
  it('puts a refused field under that field, and anything else over the form', () => {
    const refused = new HubError('One or more validation errors occurred.', 400, {
      errors: { code: ["That isn't the setup code."] }
    });
    expect(signInError(refused)).toEqual({ field: 'code', message: "That isn't the setup code." });

    const denied = new HubError("That name and password don't match an account.", 401, {
      title: "That name and password don't match an account."
    });
    expect(signInError(denied)).toEqual({
      field: '',
      message: "That name and password don't match an account."
    });

    expect(signInError(new HubError("Couldn't reach the hub", 0))).toEqual({
      field: '',
      message: "Couldn't reach the hub. Is it running?"
    });
  });
});
