import { HttpErrorResponse } from '@angular/common/http';
import { effect, inject, Injectable, signal } from '@angular/core';
import { DateAdapter } from '@angular/material/core';
import { LOCALES, AppLanguage, readableDates } from '../shared/date-only';
import { Text, TH, TH_API, TH_API_PATTERNS, TH_API_SETTINGS } from './i18n.th';

export type { AppLanguage } from '../shared/date-only';
export type { Text } from './i18n.th';

export type TextValues = Record<string, string | number | null | undefined>;

const STORAGE_KEY = 'leave_lang';

/** Activities that list settings, before and after a change. */
const SETTINGS = ['before', 'after', 'details'];

const fill = (text: string, values: TextValues) =>
  text.replace(/\{(\w+)\}/g, (placeholder, name: string) => (name in values ? String(values[name] ?? '') : placeholder));

/** The language of the app. In templates use the pipe `t`. */
@Injectable({ providedIn: 'root' })
export class I18nStore {
  private readonly dates = inject(DateAdapter, { optional: true });
  readonly lang = signal<AppLanguage>(this.readInitial());

  /** Thai names of the leave types by English name. HR can add types, so they come from the API. */
  readonly leaveTypeNames = signal<Record<string, string>>({});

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

  /** The name of a leave type, or 'Away' in the calendar. It stays English when it is not known. */
  leaveType(name: string): string {
    return this.lang() === 'th' ? this.leaveTypeNames()[name] ?? (TH as Record<string, string>)[name] ?? name : name;
  }

  /** A text of the API, with dates that are easy to read. It stays English when it has no translation. */
  fromApi(text: string): string {
    return readableDates(this.lang() === 'th' ? this.translate(text) : text, this.lang());
  }

  /** What the API says about an error, or a text of the app when it says nothing. */
  apiError(error: unknown, otherwise: Text): string {
    return error instanceof HttpErrorResponse && error.error?.message ? this.fromApi(error.error.message) : this.t(otherwise);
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
        const values: Record<string, string> = { ...groups };
        if (values['type']) {
          values['type'] = this.leaveType(values['type']);
        }

        for (const name of SETTINGS.filter((name) => values[name])) {
          values[name] = values[name].split(', ').map((part) => this.translateSetting(part)).join(', ');
        }

        return fill(thai, values);
      }
    }

    return text;
  }

  private translateSetting(text: string): string {
    const found = TH_API_SETTINGS.find(([pattern]) => pattern.test(text));
    return found ? fill(found[1], found[0].exec(text)?.groups ?? {}) : text;
  }

  private readInitial(): AppLanguage {
    try {
      return globalThis.localStorage?.getItem(STORAGE_KEY) === 'th' ? 'th' : 'en';
    } catch {
      return 'en';
    }
  }
}
