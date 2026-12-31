import { booleanAttribute, Component, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { SkeletonListComponent } from './skeleton-list.component';
import { TranslatePipe } from './translate.pipe';

/** What a list shows while it has nothing to show: it is loading, that failed, or it is empty. */
@Component({
  selector: 'app-list-state',
  imports: [MatButtonModule, MatIconModule, SkeletonListComponent, TranslatePipe],
  template: `
    @if (loading() || loadingMore()) {
      <span class="cdk-visually-hidden">{{ 'Loading…' | t }}</span>
      <app-skeleton-list [rows]="loading() ? 3 : 2" [columns]="columns()" [withoutHeader]="!loading()" />
    } @else if (failed()) {
      <p>
        <mat-icon aria-hidden="true">cloud_off</mat-icon>
        {{ 'This could not be loaded.' | t }}
        <button mat-button type="button" (click)="retry.emit()">{{ 'Try again' | t }}</button>
      </p>
    } @else if (empty()) {
      <p><mat-icon aria-hidden="true">{{ icon() }}</mat-icon>{{ text() ?? ('Nothing here yet.' | t) }}</p>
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
  /** The next page of a list that already has rows. */
  readonly loadingMore = input(false, { transform: booleanAttribute });
  /** The names of the columns when the list is a table, with an empty one for buttons. */
  readonly columns = input<readonly string[] | null>(null);
  readonly failed = input(false, { transform: booleanAttribute });
  readonly empty = input(false, { transform: booleanAttribute });
  readonly icon = input('inbox');
  readonly text = input<string>();
  readonly retry = output<void>();
}
