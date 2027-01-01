import { DOCUMENT, inject, InjectionToken } from '@angular/core';

/** Leaves the app, for example to sign in at the company. Tests replace it. */
export const OPEN_EXTERNAL_PAGE = new InjectionToken<(url: string) => void>('OPEN_EXTERNAL_PAGE', {
  factory: () => {
    const document = inject(DOCUMENT);
    return (url) => document.location.assign(url);
  }
});
