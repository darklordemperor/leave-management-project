import { booleanAttribute, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { SkeletonComponent } from '../shared/skeleton.component';
import { TranslatePipe } from '../shared/translate.pipe';

/** One number of the dashboard. A dash when it could not be loaded. */
@Component({
  selector: 'app-stat',
  imports: [MatIconModule, SkeletonComponent, TranslatePipe],
  template: `
    <mat-icon aria-hidden="true">{{ icon() }}</mat-icon>
    <div>
      @if (loading()) {
        <span class="cdk-visually-hidden">{{ 'Loading…' | t }}</span>
        <app-skeleton width="56px" height="28px" />
      } @else {
        <strong>{{ value() ?? '–' }}</strong>
      }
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

    app-skeleton {
      margin: 4px 0;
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
  readonly loading = input(false, { transform: booleanAttribute });
}
