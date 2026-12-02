import { dev } from '$app/env';
import { error } from '@sveltejs/kit';

// The component gallery exists only in development builds.
export function load(): void {
  if (!dev) error(404, 'Not found');
}
