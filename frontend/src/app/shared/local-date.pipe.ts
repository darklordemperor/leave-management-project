import { inject, Pipe, PipeTransform } from '@angular/core';
import { I18nStore } from '../core/i18n.store';
import { LOCALES } from './date-only';

const FORMATS = {
  time: { dateStyle: 'medium', timeStyle: 'short' },
  // A month comes as its first day, which is another month in some time zones
  month: { month: 'long', year: 'numeric', timeZone: 'UTC' }
} satisfies Record<string, Intl.DateTimeFormatOptions>;

/** A time or a month in the language of the user. */
@Pipe({ name: 'localDate', pure: false })
export class LocalDatePipe implements PipeTransform {
  private readonly i18n = inject(I18nStore);

  transform(value: string, format: keyof typeof FORMATS): string {
    return new Intl.DateTimeFormat(LOCALES[this.i18n.lang()], FORMATS[format]).format(new Date(value));
  }
}
