import { effect, inject, Injectable, signal } from '@angular/core';
import { DateAdapter } from '@angular/material/core';
import { LOCALES, AppLanguage, readableDates } from '../shared/date-only';
import { Text, TH, TH_API, TH_API_PATTERNS } from './i18n.th';

export type { AppLanguage } from '../shared/date-only';
export type { Text } from './i18n.th';

export type TextValues = Record<string, string | number | null | undefined>;

const STORAGE_KEY = 'leave_lang';

const fill = (text: string, values: TextValues) =>
  text.replace(/\{(\w+)\}/g, (placeholder, name: string) => (name in values ? String(values[name] ?? '') : placeholder));

/** The language of the app. In templates use the pipe `t`. */
@Injectable({ providedIn: 'root' })
export class I18nStore {
  private readonly dates = inject(DateAdapter, { optional: true });
  readonly lang = signal<AppLanguage>(this.readInitial());

  constructor() {
    effect(() => {
      const lang = this.lang();
      document.documentElement.lang = lang;
      this.dates?.setLocale(LOCALES[lang]);
    });
  }

  /** A text of the app. The English text is its own key. */
  t(text: Text, values: TextValues = {}): string {
    return fill(this.lang() === 'th' ? TH[text] : text, values);
  }

  /** A text of the API, with dates that are easy to read. It stays English when it has no translation. */
  fromApi(text: string): string {
    return readableDates(this.lang() === 'th' ? this.translate(text) : text, this.lang());
  }

  toggle(): void {
    const next: AppLanguage = this.lang() === 'en' ? 'th' : 'en';
    this.lang.set(next);
    try {
      globalThis.localStorage?.setItem(STORAGE_KEY, next);
    } catch {
      // Ignore storage errors in restricted contexts
    }
  }

  private translate(text: string): string {
    const known = TH_API[text] ?? (TH as Record<string, string>)[text];
    if (known) {
      return known;
    }

    for (const [pattern, thai] of TH_API_PATTERNS) {
      const groups = pattern.exec(text)?.groups;
      if (groups) {
        return fill(thai, groups['type'] ? { ...groups, type: TH[groups['type'] as Text] } : groups);
      }
    }

    return text;
  }

  private readInitial(): AppLanguage {
    try {
      return globalThis.localStorage?.getItem(STORAGE_KEY) === 'th' ? 'th' : 'en';
    } catch {
      return 'en';
    }
  }
}
