import { Component } from '@angular/core';
import { ApiKeysComponent } from './api-keys.component';
import { FailedEventsComponent } from './failed-events.component';
import { WebhooksComponent } from './webhooks.component';

/** The tab for the connections with other systems. */
@Component({
  selector: 'app-admin-system',
  imports: [ApiKeysComponent, FailedEventsComponent, WebhooksComponent],
  template: `
    <div class="content-layout single">
      <app-api-keys />
      <app-webhooks />
      <app-failed-events />
    </div>
  `
})
export class AdminSystemComponent {}
