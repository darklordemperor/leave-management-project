import { isDevMode } from '@angular/core';
import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

bootstrapApplication(App, appConfig)
  .catch((err) => console.error(err));

// For the page without a connection, and for push messages. Some private windows do not allow it
if ('serviceWorker' in navigator && !isDevMode()) {
  navigator.serviceWorker.register('/sw.js').catch(() => undefined);
}
