import { Component, computed, input } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { SkeletonComponent } from './skeleton.component';
import { SkeletonListComponent } from './skeleton-list.component';
import { TranslatePipe } from './translate.pipe';

/** The shape of a whole page. Stands there after a reload, until it is clear who is signed in. */
@Component({
  selector: 'app-page-skeleton',
  imports: [MatCardModule, SkeletonComponent, SkeletonListComponent, TranslatePipe],
  template: `
    <span class="cdk-visually-hidden" role="status">{{ 'Loading…' | t }}</span>
    <section class="content-layout single" aria-hidden="true">
      <app-skeleton width="220px" height="36px" />
      @switch (page()) {
        @case ('/employee/leave') {
          <div class="content-layout">
            <mat-card>
              <mat-card-content class="fields">
                <app-skeleton width="60%" height="24px" />
                <app-skeleton width="85%" />
                @for (field of [1, 2, 3]; track field) {
                  <app-skeleton height="56px" />
                }
                <app-skeleton height="124px" />
                <app-skeleton height="40px" round />
              </mat-card-content>
            </mat-card>
            <mat-card class="top">
              <mat-card-content>
                <app-skeleton class="title" width="140px" height="24px" />
                <app-skeleton-list [rows]="4" />
              </mat-card-content>
            </mat-card>
          </div>
        }
        @case ('/manager/requests') {
          <mat-card>
            <mat-card-content>
              <app-skeleton class="title" width="140px" height="24px" />
              <app-skeleton width="360px" height="56px" />
            </mat-card-content>
          </mat-card>
          <mat-card>
            <mat-card-content>
              <app-skeleton class="title" width="140px" height="24px" />
              <app-skeleton-list [columns]="[' ', ' ', ' ', ' ', ' ', '']" />
            </mat-card-content>
          </mat-card>
        }
        @case ('/admin/users') {
          <app-skeleton width="360px" height="48px" />
          @for (columns of [6, 4]; track columns) {
            <mat-card>
              <mat-card-content>
                <app-skeleton class="title" width="140px" height="24px" />
                <app-skeleton-list [rows]="4" [columns]="columns === 6 ? [' ', ' ', ' ', ' ', ' ', ' '] : [' ', ' ', ' ', ' ']" />
              </mat-card-content>
            </mat-card>
          }
        }
        @default {
          <div class="stats">
            @for (stat of [1, 2, 3]; track stat) {
              <mat-card><mat-card-content><app-skeleton height="54px" /></mat-card-content></mat-card>
            }
          </div>
          <mat-card>
            <mat-card-content>
              <app-skeleton class="title" width="160px" height="24px" />
              <app-skeleton-list />
            </mat-card-content>
          </mat-card>
        }
      }
    </section>
  `,
  styles: `
    .title {
      margin-bottom: 16px;
    }

    .fields {
      display: grid;
      gap: 24px;
    }

    .top {
      align-self: start;
    }
  `
})
export class PageSkeletonComponent {
  readonly path = input.required<string>();
  /** The tabs of the admin area look the same. */
  readonly page = computed(() => (this.path().startsWith('/admin/users') ? '/admin/users' : this.path()));
}
