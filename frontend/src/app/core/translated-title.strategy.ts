import { effect, inject, Injectable, signal } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';
import { I18nStore, Text } from './i18n.store';

/** The titles of the routes are texts of the app, and follow the language also without another navigation. */
@Injectable()
export class TranslatedTitleStrategy extends TitleStrategy {
  private readonly page = signal<Text | undefined>(undefined);

  constructor() {
    super();
    const title = inject(Title);
    const i18n = inject(I18nStore);
    effect(() => {
      const page = this.page();
      const app = i18n.t('Leave Management');
      title.setTitle(page ? `${i18n.t(page)} | ${app}` : app);
    });
  }

  override updateTitle(snapshot: RouterStateSnapshot): void {
    this.page.set(this.buildTitle(snapshot) as Text | undefined);
  }
}
