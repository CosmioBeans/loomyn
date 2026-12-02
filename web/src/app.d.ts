// See https://svelte.dev/docs/kit/types#app.d.ts
// for information about these interfaces
declare global {
  namespace App {
    // interface Error {}
    // interface Locals {}
    // interface PageData {}
    /** Shallow-routing state: the lamp or room whose detail is open (Back closes it). */
    interface PageState {
      lamp?: string;
      room?: string;
    }
    // interface Platform {}
  }
}

export {};
