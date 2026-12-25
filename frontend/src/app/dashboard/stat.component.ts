import { Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';

/** One number of the dashboard. A dash as long as it is not known. */
@Component({
  selector: 'app-stat',
  imports: [MatIconModule],
  template: `
    <mat-icon aria-hidden="true">{{ icon() }}</mat-icon>
    <div>
      <strong>{{ value() ?? '–' }}</strong>
      <span class="muted">{{ label() }}</span>
    </div>
  `,
  styles: `
    :host {
      display: flex;
      align-items: center;
      gap: 16px;
      padding: 20px;
      border-radius: 12px;
      background: var(--mat-sys-surface-container-lowest);
      box-shadow: var(--app-shadow-card);
    }

    mat-icon {
      padding: 12px;
      border-radius: 12px;
      background: var(--mat-sys-primary-container);
      color: var(--mat-sys-on-primary-container);
    }

    div {
      display: grid;
    }

    strong {
      font: var(--mat-sys-headline-medium);
      font-weight: 700;
    }
  `
})
export class StatComponent {
  readonly icon = input.required<string>();
  readonly label = input.required<string>();
  readonly value = input<string | number | null>();
}
