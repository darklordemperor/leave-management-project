import { booleanAttribute, Component, computed, input } from '@angular/core';
import { SkeletonComponent } from './skeleton.component';

/** Rows that are still loading: like `app-leave-row`, or like a table when the names of its columns are given. */
@Component({
  selector: 'app-skeleton-list',
  imports: [SkeletonComponent],
  template: `
    @if (columns(); as columns) {
      @if (!withoutHeader()) {
        <div class="table-row head">
          @for (column of columns; track $index) {
            <strong>{{ column }}</strong>
          }
        </div>
      }
      @for (row of numbers(); track row) {
        <div class="table-row">
          @for (column of columns; track $index) {
            <div class="cell">
              <span class="label">{{ column }}</span>
              <!-- Without a name it is the column with the buttons -->
              @if (column) {
                <app-skeleton [width]="row % 2 ? '60%' : '75%'" />
              } @else {
                <app-skeleton width="180px" height="36px" round />
              }
            </div>
          }
        </div>
      }
    } @else {
      @for (row of numbers(); track row) {
        <div class="leave-row">
          <app-skeleton width="40px" height="40px" round />
          <div class="text">
            <app-skeleton [width]="row % 2 ? '72px' : '96px'" />
            <app-skeleton [width]="row % 2 ? '180px' : '150px'" />
          </div>
          <app-skeleton width="82px" height="26px" round />
        </div>
      }
    }
  `,
  host: { 'aria-hidden': 'true' },
  styles: `
    :host {
      display: block;
    }

    .leave-row {
      display: flex;
      align-items: center;
      gap: 16px;
      padding: 12px 0;
      border-top: 1px solid var(--mat-sys-outline-variant);
    }

    .leave-row:first-child {
      border-top: 0;
    }

    .leave-row > app-skeleton {
      flex: none;
    }

    .text {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      flex: 1;
      gap: 8px;
      min-width: 0;
      padding: 3px 0;
    }

    .table-row {
      display: grid;
      grid-auto-flow: column;
      grid-auto-columns: minmax(0, 1fr);
      align-items: center;
      min-height: 52px;
      border-top: 1px solid var(--mat-sys-outline-variant);
    }

    .table-row:first-child {
      border-top: 0;
    }

    .head {
      min-height: 56px;
    }

    .table-row > * {
      padding: 0 16px;
    }

    .label {
      display: none;
    }

    /* Like .data-table on small screens */
    @media (max-width: 720px) {
      .table-row {
        display: block;
        padding: 12px 0;
      }

      .table-row.head {
        display: none;
      }

      .head + .table-row {
        border-top: 0;
      }

      .cell {
        display: flex;
        align-items: center;
        gap: 12px;
        min-height: 20px;
        padding: 4px 16px;
      }

      .label:not(:empty) {
        display: block;
        flex: 0 0 88px;
        color: var(--mat-sys-on-surface-variant);
      }
    }
  `
})
export class SkeletonListComponent {
  readonly rows = input(3);
  readonly columns = input<readonly string[] | null>(null);
  readonly withoutHeader = input(false, { transform: booleanAttribute });
  readonly numbers = computed(() => Array.from({ length: this.rows() }, (_, row) => row));
}
