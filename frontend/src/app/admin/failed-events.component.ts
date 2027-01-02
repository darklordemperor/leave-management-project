import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore, Text } from '../core/i18n.store';
import { ApiResponse, FailedEvent, Page } from '../core/models';
import { LeavePeriodPipe } from '../shared/leave-period.pipe';
import { LocalDatePipe } from '../shared/local-date.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

const URL = `${API_BASE_URL}/api/failed-events`;

/** Events that did not become a notification (dead letters), as a card of the admin area. There is none when all is well. */
@Component({
  selector: 'app-failed-events',
  imports: [MatButtonModule, MatCardModule, MatTableModule, LeavePeriodPipe, LocalDatePipe, TranslatePipe],
  template: `
    @if (events().length > 0) {
      <mat-card>
        <mat-card-header><h2 mat-card-title>{{ 'Notifications that failed' | t }}</h2></mat-card-header>
        <mat-card-content>
          <p class="muted">{{ 'Nobody was told about these changes of leave. The leave itself is right. Try again after the cause is fixed.' | t }}</p>
          <table mat-table [dataSource]="events()" class="data-table">
            <ng-container matColumnDef="event">
              <th mat-header-cell *matHeaderCellDef>{{ 'Event' | t }}</th>
              <td mat-cell [attr.data-label]="'Event' | t" *matCellDef="let event">
                {{ event.type ?? ('Cannot be read' | t) }}
                @if (event.startDate && event.endDate) {
                  <br />{{ event | leavePeriod }}
                }
              </td>
            </ng-container>
            <ng-container matColumnDef="failedAt">
              <th mat-header-cell *matHeaderCellDef>{{ 'Failed at' | t }}</th>
              <td mat-cell [attr.data-label]="'Failed at' | t" *matCellDef="let event">{{ event.failedAt | localDate: 'time' }}</td>
            </ng-container>
            <ng-container matColumnDef="error">
              <th mat-header-cell *matHeaderCellDef>{{ 'Reason' | t }}</th>
              <td mat-cell class="reason" [attr.data-label]="'Reason' | t" *matCellDef="let event">{{ event.error }}</td>
            </ng-container>
            <ng-container matColumnDef="actions">
              <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">{{ 'Actions' | t }}</span></th>
              <td mat-cell *matCellDef="let event">
                <button mat-button [disabled]="busy()" (click)="retry(event)">{{ 'Try again' | t }}</button>
                <button mat-button class="danger" [disabled]="busy()" (click)="remove(event)">{{ 'Remove' | t }}</button>
              </td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="columns"></tr>
            <tr mat-row *matRowDef="let row; columns: columns"></tr>
          </table>
          @if (nextCursor()) {
            <button mat-stroked-button [disabled]="busy()" (click)="loadMore()">{{ 'Load more' | t }}</button>
          }
        </mat-card-content>
      </mat-card>
    }
  `,
  styles: `
    .reason {
      overflow-wrap: anywhere;
    }
  `
})
export class FailedEventsComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);

  readonly columns = ['event', 'failedAt', 'error', 'actions'];
  readonly events = signal<FailedEvent[]>([]);
  readonly nextCursor = signal<string | null>(null);
  readonly busy = signal(false);

  ngOnInit(): void {
    this.load().catch(() => undefined);
  }

  async loadMore(): Promise<void> {
    const cursor = this.nextCursor();
    if (cursor) {
      const page = await this.fetch({ cursor }).catch(() => null);
      this.events.update((events) => [...events, ...(page?.items ?? [])]);
      this.nextCursor.set(page?.nextCursor ?? null);
    }
  }

  async retry({ id }: FailedEvent): Promise<void> {
    await this.change(() => firstValueFrom(this.http.post(`${URL}/${id}/retry`, null)), 'The notification was sent');
  }

  async remove({ id }: FailedEvent): Promise<void> {
    await this.change(() => firstValueFrom(this.http.delete(`${URL}/${id}`)), 'Removed without a notification');
  }

  private async load(): Promise<void> {
    const page = await this.fetch({});
    this.events.set(page?.items ?? []);
    this.nextCursor.set(page?.nextCursor ?? null);
  }

  private async fetch(params: Record<string, string>): Promise<Page<FailedEvent> | null | undefined> {
    return (await firstValueFrom(this.http.get<ApiResponse<Page<FailedEvent>>>(URL, { params }))).data;
  }

  private async change(work: () => Promise<unknown>, done: Text): Promise<void> {
    this.busy.set(true);
    try {
      await work();
      this.snackBar.open(this.i18n.t(done), this.i18n.t('Close'), { duration: 2500 });
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Something went wrong'), this.i18n.t('Close'), { duration: 5000 });
    } finally {
      this.busy.set(false);
    }

    await this.load().catch(() => undefined);
  }
}
