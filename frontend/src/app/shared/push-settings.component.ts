import { Component, inject, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Text } from '../core/i18n.store';
import { PushStore } from '../core/push.store';
import { TranslatePipe } from './translate.pipe';

/** Turns the notifications of this device on and off. Empty when the server cannot send any. */
@Component({
  selector: 'app-push-settings',
  imports: [MatButtonModule, TranslatePipe],
  template: `
    @if (push.available()) {
      <h3>{{ 'Notifications on this device' | t }}</h3>
      @if (!push.supported) {
        <p>{{ 'This browser cannot show them. On an iPhone or iPad, add the app to the home screen first, and open it from there.' | t }}</p>
      } @else {
        <p>{{ 'They also arrive while the app is closed, and only say that there is news, not about whom.' | t }}</p>
        <button mat-stroked-button [disabled]="busy()" (click)="toggle()">{{ (push.enabled() ? 'Turn off' : 'Turn on') | t }}</button>
      }
      <p role="status">
        @if (result(); as text) {
          {{ text | t }}
        }
      </p>
    }
  `,
  styles: `
    h3 {
      margin: 0 0 8px;
      font-size: 1rem;
    }

    p {
      margin: 0 0 8px;
    }
  `
})
export class PushSettingsComponent implements OnInit {
  readonly push = inject(PushStore);
  readonly busy = signal(false);
  readonly result = signal<Text | null>(null);

  ngOnInit(): void {
    this.push.load().catch(() => undefined);
  }

  async toggle(): Promise<void> {
    this.busy.set(true);
    try {
      if (this.push.enabled()) {
        await this.push.turnOff();
        this.result.set('This device gets no more notifications');
      } else {
        this.result.set((await this.push.turnOn())
          ? 'This device now gets notifications'
          : 'The browser does not allow notifications. Change it in the settings of the browser for this site.');
      }
    } catch {
      this.result.set('Something went wrong');
    } finally {
      this.busy.set(false);
    }
  }
}
