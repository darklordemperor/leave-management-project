import { inject, Pipe, PipeTransform } from '@angular/core';
import { I18nStore, Text, TextValues } from '../core/i18n.store';

/** A text of the app in the language of the user: `{{ 'Save' | t }}`. Not pure, because the language can change. */
@Pipe({ name: 't', pure: false })
export class TranslatePipe implements PipeTransform {
  private readonly i18n = inject(I18nStore);

  transform(text: Text, values?: TextValues): string {
    return this.i18n.t(text, values);
  }
}
