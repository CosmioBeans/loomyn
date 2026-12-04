import { afterEach, describe, expect, it, vi, type Mock } from 'vitest';
import { api, HubError, moved, onSignInNeeded, REQUEST_TIMEOUT_MS, swapped } from './api';

describe('moved', () => {
  it('swaps an item with its neighbor', () => {
    expect(moved(['a', 'b', 'c'], 1, -1)).toEqual(['b', 'a', 'c']);
    expect(moved(['a', 'b', 'c'], 1, 1)).toEqual(['a', 'c', 'b']);
  });

  it('leaves the list alone at the ends', () => {
    expect(moved(['a', 'b'], 0, -1)).toEqual(['a', 'b']);
    expect(moved(['a', 'b'], 1, 1)).toEqual(['a', 'b']);
  });
});

describe('swapped', () => {
  it('swaps two items wherever they are', () => {
    expect(swapped(['a', 'b', 'c', 'd'], 'a', 'c')).toEqual(['c', 'b', 'a', 'd']);
    expect(swapped(['a', 'b'], 'a', 'x')).toEqual(['a', 'b']);
  });
});

describe('HubError', () => {
  it('gives the message for a field, and the best single explanation', () => {
    const error = new HubError('One or more validation errors occurred.', 400, {
      errors: { name: ['"Office" is already used.'] }
    });
    expect(error.fieldError('name')).toBe('"Office" is already used.');
    expect(error.explanation).toBe('"Office" is already used.');
    expect(new HubError('Not found', 404, { detail: 'There is no room "x".' }).explanation).toBe(
      'There is no room "x".'
    );
  });
});

describe('requests', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  /** Answers every request with this response (or failure). */
  function hubAnswers(answer: () => Promise<Response>): Mock<typeof globalThis.fetch> {
    const fetch = vi.fn<typeof globalThis.fetch>(answer);
    vi.stubGlobal('fetch', fetch);
    return fetch;
  }

  const json = (body: unknown, status = 200): Response =>
    new Response(JSON.stringify(body), {
      status,
      headers: { 'Content-Type': 'application/json' }
    });

  it('gives every request a time limit', async () => {
    const timeout = vi.spyOn(AbortSignal, 'timeout');
    const fetch = hubAnswers(() => Promise.resolve(json([])));
    await api.lamps();
    expect(timeout).toHaveBeenCalledWith(REQUEST_TIMEOUT_MS);
    expect(REQUEST_TIMEOUT_MS).toBe(20_000);
    expect(fetch.mock.calls[0]?.[1]?.signal).toBe(timeout.mock.results[0]?.value);
  });

  it('turns a request that ran out of time into status 0', async () => {
    hubAnswers(() =>
      Promise.reject(new DOMException('The operation was aborted due to timeout', 'TimeoutError'))
    );
    await expect(api.home()).rejects.toMatchObject({
      name: 'HubError',
      status: 0,
      message: "The hub didn't answer in time"
    });
  });

  it('turns a network failure into status 0', async () => {
    hubAnswers(() => Promise.reject(new TypeError('Failed to fetch')));
    const error = await api.home().catch((e: unknown) => e);
    expect(error).toMatchObject({ status: 0, message: "Couldn't reach the hub" });
    expect((error as HubError).problem?.detail).toBeUndefined();
  });

  it('keeps the status when a body is empty or not JSON', async () => {
    hubAnswers(() => Promise.resolve(new Response('<html>Bad gateway</html>', { status: 200 })));
    await expect(api.home()).rejects.toMatchObject({ name: 'HubError', status: 200 });

    hubAnswers(() => Promise.resolve(new Response('', { status: 200 })));
    await expect(api.lamps()).rejects.toMatchObject({ name: 'HubError', status: 200 });

    hubAnswers(() =>
      Promise.resolve(
        new Response('{"title":', {
          status: 502,
          headers: { 'Content-Type': 'application/problem+json' }
        })
      )
    );
    const error = await api.command('a', { power: true }).catch((e: unknown) => e);
    expect(error).toBeInstanceOf(HubError);
    expect(error).toMatchObject({
      status: 502,
      message: 'The hub answered 502',
      problem: undefined
    });
    expect((error as HubError).lampDidNotAnswer).toBe(true);
  });

  it('reads a problem answer, and nothing from a 204', async () => {
    hubAnswers(() =>
      Promise.resolve(json({ title: 'Not found', detail: 'There is no room "x".' }, 404))
    );
    await expect(api.renameRoom('x', 'Hall')).rejects.toMatchObject({
      status: 404,
      message: 'Not found',
      explanation: 'There is no room "x".'
    });

    hubAnswers(() => Promise.resolve(new Response(null, { status: 204 })));
    await expect(api.deleteRoom('office')).resolves.toBeUndefined();
  });

  describe('a request that needs a sign-in', () => {
    afterEach(() => onSignInNeeded(undefined));

    const refused = (): Response =>
      new Response(JSON.stringify({ title: 'Sign in to do this.', status: 401 }), {
        status: 401,
        headers: { 'Content-Type': 'application/problem+json' }
      });

    /** The hub refuses the first request, then answers the rest with `then`. */
    function refusedOnce(then: () => Response): Mock<typeof globalThis.fetch> {
      let first = true;
      return hubAnswers(() => {
        const answer = first ? refused() : then();
        first = false;
        return Promise.resolve(answer);
      });
    }

    it('asks for a sign-in, then sends the same request once more', async () => {
      const fetch = refusedOnce(() => json({ id: 'hall', name: 'Hall' }));
      const signIn = vi.fn(() => Promise.resolve(true));
      onSignInNeeded(signIn);
      await expect(api.renameRoom('hall', 'Hall')).resolves.toEqual({ id: 'hall', name: 'Hall' });
      expect(signIn).toHaveBeenCalledOnce();
      expect(fetch).toHaveBeenCalledTimes(2);
      expect(fetch.mock.calls[1]?.[0]).toBe('/api/rooms/hall');
      expect(fetch.mock.calls[1]?.[1]?.body).toBe(JSON.stringify({ name: 'Hall' }));
    });

    it('gives up when nobody signs in, or the hub refuses again', async () => {
      const fetch = hubAnswers(() => Promise.resolve(refused()));
      onSignInNeeded(() => Promise.resolve(false));
      await expect(api.addRoom('Hall')).rejects.toMatchObject({ status: 401, signInNeeded: true });
      expect(fetch).toHaveBeenCalledOnce();

      fetch.mockClear();
      onSignInNeeded(() => Promise.resolve(true));
      await expect(api.addRoom('Hall')).rejects.toMatchObject({ status: 401 });
      expect(fetch).toHaveBeenCalledTimes(2);
    });

    it('never asks while signing in: a 401 there is a wrong name or password', async () => {
      hubAnswers(() => Promise.resolve(refused()));
      const signIn = vi.fn(() => Promise.resolve(true));
      onSignInNeeded(signIn);
      await expect(api.signIn('Alex', 'wrong')).rejects.toMatchObject({ status: 401 });
      await expect(api.resetPassword('Alex', '1', 'x')).rejects.toMatchObject({ status: 401 });
      expect(signIn).not.toHaveBeenCalled();
    });

    it('explains too many tries with the wait', async () => {
      hubAnswers(() =>
        Promise.resolve(
          json(
            { title: 'Too many tries.', detail: 'Try again in 30 seconds.', retryAfter: 30 },
            429
          )
        )
      );
      const error = (await api.signIn('Alex', 'x').catch((e: unknown) => e)) as HubError;
      expect(error.retryAfter).toBe(30);
      expect(error.explanation).toBe('Too many tries. Try again in 30 seconds.');
    });
  });

  it('sends the lamp id escaped in the command path', async () => {
    const fetch = hubAnswers(() => Promise.resolve(json({})));
    await api.command('desk lamp/1', { power: true });
    expect(fetch.mock.calls[0]?.[0]).toBe('/api/lamps/desk%20lamp%2F1/command');
  });
});
