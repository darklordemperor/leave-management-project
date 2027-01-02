import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { ApiResponse, LoginAttempt, Page } from '../core/models';
import { LocalDatePipe } from '../shared/local-date.pipe';
import { ReadableDatesPipe } from '../shared/readable-dates.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

/** Who signed in, and who failed to, as a card of the admin area. */
@Component({
  selector: 'app-login-history',
  imports: [
    MatCardModule,
    MatTableModule,
    LocalDatePipe,
    ReadableDatesPipe,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header>
        <h2 mat-card-title>{{ 'Login audit history' | t }}</h2>
      </mat-card-header>
      <mat-card-content>
        @if (loginHistory().length > 0) {
          <table mat-table [dataSource]="loginHistory()" class="data-table">
            <ng-container matColumnDef="createdAt">
              <th mat-header-cell *matHeaderCellDef>{{ 'Date' | t }}</th>
              <td mat-cell [attr.data-label]="'Date' | t" *matCellDef="let item">{{ item.createdAt | localDate: 'time' }}</td>
            </ng-container>
            <ng-container matColumnDef="username">
              <th mat-header-cell *matHeaderCellDef>{{ 'Username' | t }}</th>
              <td mat-cell [attr.data-label]="'Username' | t" *matCellDef="let item">{{ item.username }}</td>
            </ng-container>
            <ng-container matColumnDef="result">
              <th mat-header-cell *matHeaderCellDef>{{ 'Result' | t }}</th>
              <td mat-cell [attr.data-label]="'Result' | t" *matCellDef="let item">{{ (item.succeeded ? 'Succeeded' : (item.failureReason || 'Failed')) | readableDates }}</td>
            </ng-container>
            <ng-container matColumnDef="ip">
              <th mat-header-cell *matHeaderCellDef>{{ 'IP' | t }}</th>
              <td mat-cell [attr.data-label]="'IP' | t" *matCellDef="let item">{{ item.ipAddress || '-' }}</td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="loginColumns"></tr>
            <tr mat-row *matRowDef="let row; columns: loginColumns"></tr>
          </table>
        }
      </mat-card-content>
    </mat-card>
  `
})
export class LoginHistoryComponent implements OnInit {
  private readonly http = inject(HttpClient);

  readonly loginHistory = signal<LoginAttempt[]>([]);
  readonly loginColumns = ['createdAt', 'username', 'result', 'ip'];

  ngOnInit(): void {
    this.load().catch(() => undefined);
  }

  private async load(): Promise<void> {
    const { data } = await firstValueFrom(this.http.get<ApiResponse<Page<LoginAttempt>>>(`${API_BASE_URL}/api/admin/login-history`));
    this.loginHistory.set(data?.items ?? []);
  }
}
