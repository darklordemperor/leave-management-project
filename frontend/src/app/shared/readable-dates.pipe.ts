import { inject, Pipe, PipeTransform } from '@angular/core';
import { I18nStore } from '../core/i18n.store';

/** A text or a day of the API in the language of the user. */
@Pipe({ name: 'readableDates', pure: false })
export class ReadableDatesPipe implements PipeTransform {
  private readonly i18n = inject(I18nStore);

  transform(text: string): string {
    return this.i18n.fromApi(text);
  }
}
