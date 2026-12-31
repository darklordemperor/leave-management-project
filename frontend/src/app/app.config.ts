import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { MAT_DATE_LOCALE, MAT_NATIVE_DATE_FORMATS, provideNativeDateAdapter } from '@angular/material/core';
import { provideRouter, TitleStrategy } from '@angular/router';
import { authInterceptor } from './core/auth.interceptor';
import { TranslatedTitleStrategy } from './core/translated-title.strategy';

import { routes } from './app.routes';

/** With the name of the month, because everybody reads 07/01/2027 differently, also the date picker when it is typed. */
const DATE_FORMATS = {
  ...MAT_NATIVE_DATE_FORMATS,
  display: { ...MAT_NATIVE_DATE_FORMATS.display, dateInput: { day: 'numeric', month: 'short', year: 'numeric' } }
};

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes),
    { provide: TitleStrategy, useClass: TranslatedTitleStrategy },
    provideHttpClient(withInterceptors([authInterceptor])),
    { provide: MAT_DATE_LOCALE, useValue: 'en-GB' },
    provideNativeDateAdapter(DATE_FORMATS)
  ]
};
