import { Injectable, signal } from '@angular/core';

export type ThemeMode = 'light' | 'dark' | 'system';

const STORAGE_KEY = 'leave_theme';

@Injectable({ providedIn: 'root' })
export class ThemeStore {
  readonly mode = signal<ThemeMode>(this.readInitial());

  constructor() {
    this.apply(this.mode());
  }

  cycle(): void {
    const next: ThemeMode = this.mode() === 'light' ? 'dark' : this.mode() === 'dark' ? 'system' : 'light';
    this.mode.set(next);
    this.apply(next);
    try {
      globalThis.localStorage?.setItem(STORAGE_KEY, next);
    } catch {
      // Ignore storage errors
    }
  }

  private apply(mode: ThemeMode): void {
    if (typeof document === 'undefined') {
      return;
    }
    document.body.dataset['theme'] = mode;
    document.body.style.colorScheme = mode === 'system' ? 'light dark' : mode;
  }

  private readInitial(): ThemeMode {
    try {
      const saved = globalThis.localStorage?.getItem(STORAGE_KEY);
      return saved === 'dark' || saved === 'system' ? saved : 'light';
    } catch {
      return 'light';
    }
  }
}
