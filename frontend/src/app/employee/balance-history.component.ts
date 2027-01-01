import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { ActivatedRoute } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore, Text } from '../core/i18n.store';
import { ApiResponse, LeaveBalanceChange, Page } from '../core/models';
import { LOCALES } from '../shared/date-only';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { ListStateComponent } from '../shared/list-state.component';
import { TranslatePipe } from '../shared/translate.pipe';

const REASONS: Record<LeaveBalanceChange['reason'], Text> = {
  Opening: 'Balance when this history began',
  Entitlement: 'Days of the year',
  CarriedOver: 'Carried over from the year before',
  LeaveTaken: 'Leave',
  LeaveReturned: 'Leave cancelled, changed, or not approved',
  HolidayReturned: 'New public holiday',
  AdjustedByHr: 'Changed by HR',
  CarryOverExpired: 'Days of last year expired',
  LastDayChanged: 'Part of the year until the last working day',
  Overtime: 'Time off for overtime',
  OvertimeExpired: 'Time off for overtime expired'
};

/** When and why leave days changed: the own ones, or for HR those of the employee in the address. */
@Component({
  selector: 'app-balance-history',
  imports: [MatButtonModule, MatCardModule, MatTableModule, LeaveTypeNamePipe, ListStateComponent, TranslatePipe],
  template: `
    <section class="content-layout single">
      <h1 class="page-title">{{ 'Leave balance history' | t }}</h1>
      <mat-card>
        <mat-card-content>
          @if (changes().length > 0) {
            <table mat-table [dataSource]="changes()" class="data-table">
              <ng-container matColumnDef="createdAt">
                <th mat-header-cell *matHeaderCellDef>{{ 'Date' | t }}</th>
                <td mat-cell [attr.data-label]="'Date' | t" *matCellDef="let change">{{ formatDate(change.createdAt) }}</td>
              </ng-container>
              <ng-container matColumnDef="leaveType">
                <th mat-header-cell *matHeaderCellDef>{{ 'Type' | t }}</th>
                <td mat-cell [attr.data-label]="'Type' | t" *matCellDef="let change">{{ change.leaveType | leaveType }}</td>
              </ng-container>
              <ng-container matColumnDef="year">
                <th mat-header-cell *matHeaderCellDef>{{ 'Year' | t }}</th>
                <td mat-cell [attr.data-label]="'Year' | t" *matCellDef="let change">{{ change.year }}</td>
              </ng-container>
              <ng-container matColumnDef="days">
                <th mat-header-cell *matHeaderCellDef>{{ 'Days' | t }}</th>
                <td mat-cell [attr.data-label]="'Days' | t" *matCellDef="let change">
                  <strong>{{ change.days > 0 ? '+' : '' }}{{ change.days }}</strong>
                </td>
              </ng-container>
              <ng-container matColumnDef="daysLeft">
                <th mat-header-cell *matHeaderCellDef>{{ 'Left after it' | t }}</th>
                <td mat-cell [attr.data-label]="'Left after it' | t" *matCellDef="let change">{{ change.daysLeft ?? '-' }}</td>
              </ng-container>
              <ng-container matColumnDef="reason">
                <th mat-header-cell *matHeaderCellDef>{{ 'Why' | t }}</th>
                <td mat-cell [attr.data-label]="'Why' | t" *matCellDef="let change">{{ reason(change) | t }}</td>
              </ng-container>
              <ng-container matColumnDef="actor">
                <th mat-header-cell *matHeaderCellDef>{{ 'By' | t }}</th>
                <td mat-cell [attr.data-label]="'By' | t" *matCellDef="let change">{{ change.actorUsername }}</td>
              </ng-container>
              <tr mat-header-row *matHeaderRowDef="columns"></tr>
              <tr mat-row *matRowDef="let row; columns: columns"></tr>
            </table>
          }
          <app-list-state
            [loading]="loading() && changes().length === 0"
            [loadingMore]="loading() && changes().length > 0"
            [columns]="columnNames()"
            [failed]="failed()"
            [empty]="changes().length === 0"
            icon="history"
            [text]="'Nothing has happened yet.' | t"
            (retry)="load()" />
          @if (nextCursor() && !loading()) {
            <button mat-button (click)="load()">{{ 'Load more' | t }}</button>
          }
        </mat-card-content>
      </mat-card>
    </section>
  `
})
export class BalanceHistoryComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly employeeId = inject(ActivatedRoute).snapshot.queryParamMap.get('employeeId');

  readonly changes = signal<LeaveBalanceChange[]>([]);
  readonly nextCursor = signal<string | null>(null);
  readonly loading = signal(false);
  readonly failed = signal(false);
  readonly columns = ['createdAt', 'leaveType', 'year', 'days', 'daysLeft', 'reason', 'actor'];
  readonly columnNames = computed(() =>
    (['Date', 'Type', 'Year', 'Days', 'Left after it', 'Why', 'By'] as const).map((name) => this.i18n.t(name)));

  ngOnInit(): void {
    void this.load();
  }

  /** The first page, or the next one. */
  async load(): Promise<void> {
    if (this.loading()) {
      return;
    }

    const cursor = this.nextCursor();
    this.loading.set(true);
    this.failed.set(false);
    try {
      const response = await firstValueFrom(
        this.http.get<ApiResponse<Page<LeaveBalanceChange>>>(`${API_BASE_URL}/api/leave-balance/history`, {
          params: { ...(this.employeeId && { employeeId: this.employeeId }), ...(cursor && { cursor }) }
        })
      );
      this.changes.update((changes) => [...changes, ...(response.data?.items ?? [])]);
      this.nextCursor.set(response.data?.nextCursor ?? null);
    } catch {
      this.failed.set(true);
    } finally {
      this.loading.set(false);
    }
  }

  reason(change: LeaveBalanceChange): Text {
    return REASONS[change.reason];
  }

  formatDate(value: string): string {
    return new Intl.DateTimeFormat(LOCALES[this.i18n.lang()], { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value));
  }
}
