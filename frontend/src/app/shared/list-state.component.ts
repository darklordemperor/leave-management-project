import { booleanAttribute, Component, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';

/** What a list shows while it has nothing to show: it is loading, that failed, or it is empty. */
@Component({
  selector: 'app-list-state',
  imports: [MatButtonModule, MatIconModule, MatProgressBarModule],
  template: `
    @if (loading()) {
      <mat-progress-bar mode="indeterminate" aria-label="Loading" />
    } @else if (failed()) {
      <p>
        <mat-icon aria-hidden="true">cloud_off</mat-icon>
        This could not be loaded.
        <button mat-button type="button" (click)="retry.emit()">Try again</button>
      </p>
    } @else if (empty()) {
      <p><mat-icon aria-hidden="true">{{ icon() }}</mat-icon>{{ text() }}</p>
    }
  `,
  host: { 'aria-live': 'polite' },
  styles: `
    :host {
      display: block;
    }

    p {
      display: grid;
      justify-items: center;
      gap: 8px;
      margin: 0;
      padding: 24px 16px;
      color: var(--mat-sys-on-surface-variant);
      text-align: center;
    }

    p > mat-icon {
      width: 40px;
      height: 40px;
      font-size: 40px;
      color: var(--mat-sys-primary);
      opacity: 0.6;
    }
  `
})
export class ListStateComponent {
  readonly loading = input(false, { transform: booleanAttribute });
  readonly failed = input(false, { transform: booleanAttribute });
  readonly empty = input(false, { transform: booleanAttribute });
  readonly icon = input('inbox');
  readonly text = input('Nothing here yet.');
  readonly retry = output<void>();
}
