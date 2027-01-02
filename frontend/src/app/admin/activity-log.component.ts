import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { ActivityLog, ApiResponse, Page } from '../core/models';
import { ListStateComponent } from '../shared/list-state.component';
import { LocalDatePipe } from '../shared/local-date.pipe';
import { ReadableDatesPipe } from '../shared/readable-dates.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

/** What everybody did, as a card of the admin area. */
@Component({
  selector: 'app-activity-log',
  imports: [
    MatButtonModule,
    MatCardModule,
    MatTableModule,
    ListStateComponent,
    LocalDatePipe,
    ReadableDatesPipe,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header>
        <h2 mat-card-title>{{ 'Activity log' | t }}</h2>
      </mat-card-header>
      <mat-card-content>
        @if (activityLogs().length > 0) {
          <table mat-table [dataSource]="activityLogs()" class="data-table">
            <ng-container matColumnDef="createdAt">
              <th mat-header-cell *matHeaderCellDef>{{ 'Date' | t }}</th>
              <td mat-cell [attr.data-label]="'Date' | t" *matCellDef="let log">{{ log.createdAt | localDate: 'time' }}</td>
            </ng-container>
            <ng-container matColumnDef="actor">
              <th mat-header-cell *matHeaderCellDef>{{ 'User' | t }}</th>
              <td mat-cell [attr.data-label]="'User' | t" *matCellDef="let log">{{ log.actorUsername }}</td>
            </ng-container>
            <ng-container matColumnDef="action">
              <th mat-header-cell *matHeaderCellDef>{{ 'Action' | t }}</th>
              <td mat-cell [attr.data-label]="'Action' | t" *matCellDef="let log">{{ actionLabel(log.action) }}</td>
            </ng-container>
            <ng-container matColumnDef="message">
              <th mat-header-cell *matHeaderCellDef>{{ 'Details' | t }}</th>
              <td mat-cell [attr.data-label]="'Details' | t" *matCellDef="let log">{{ log.message | readableDates }}</td>
            </ng-container>

            <tr mat-header-row *matHeaderRowDef="activityColumns"></tr>
            <tr mat-row *matRowDef="let row; columns: activityColumns"></tr>
          </table>
        }
        <app-list-state
          [loading]="loading()"
          [loadingMore]="loadingMore()"
          [columns]="activityColumnNames()"
          [failed]="failed()"
          [empty]="activityLogs().length === 0"
          icon="history"
          [text]="'Nothing has happened yet.' | t"
          (retry)="load()" />
        @if (nextActivityCursor() && !loadingMore()) {
          <button mat-button (click)="loadMoreActivity()">{{ 'Load more' | t }}</button>
        }
      </mat-card-content>
    </mat-card>
  `
})
export class ActivityLogComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);

  readonly loading = signal(true);
  readonly loadingMore = signal(false);
  readonly failed = signal(false);
  readonly activityLogs = signal<ActivityLog[]>([]);
  readonly nextActivityCursor = signal<string | null>(null);
  readonly activityColumns = ['createdAt', 'actor', 'action', 'message'];
  readonly activityColumnNames = computed(() =>
    (['Date', 'User', 'Action', 'Details'] as const).map((name) => this.i18n.t(name))
  );

  ngOnInit(): void {
    void this.load();
  }

  async load(): Promise<void> {
    this.loading.set(true);
    this.failed.set(false);
    try {
      const activity = await this.fetchActivity({});
      this.activityLogs.set(activity?.items ?? []);
      this.nextActivityCursor.set(activity?.nextCursor ?? null);
    } catch {
      this.failed.set(true);
    } finally {
      this.loading.set(false);
    }
  }

  async loadMoreActivity(): Promise<void> {
    const cursor = this.nextActivityCursor();
    if (!cursor) {
      return;
    }

    this.loadingMore.set(true);
    try {
      const activity = await this.fetchActivity({ cursor });
      if (this.nextActivityCursor() === cursor) {
        this.activityLogs.update((logs) => [...logs, ...(activity?.items ?? [])]);
        this.nextActivityCursor.set(activity?.nextCursor ?? null);
      }
    } finally {
      this.loadingMore.set(false);
    }
  }

  private async fetchActivity(params: Record<string, string>): Promise<Page<ActivityLog> | null> {
    const response = await firstValueFrom(
      this.http.get<ApiResponse<Page<ActivityLog>>>(`${API_BASE_URL}/api/admin/activity-logs`, { params })
    );
    return response.data;
  }

  actionLabel(action: ActivityLog['action']): string {
    return this.i18n.fromApi(action.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/\bHr\b/, 'HR'));
  }
}
