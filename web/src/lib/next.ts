/**
 * Where to go after signing in: the `next` parameter when it's a path on this site, else home.
 * Anything else (another site, "//host", "javascript:") is ignored, so a link can't send someone
 * elsewhere after they sign in.
 */
export function nextPath(next: string | null | undefined): string {
  if (!next || !next.startsWith('/') || next.startsWith('//') || next.startsWith('/\\')) return '/';
  return next;
}
