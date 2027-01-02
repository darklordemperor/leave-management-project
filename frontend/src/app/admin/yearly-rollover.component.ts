import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { ApiResponse, LeavePolicy, RolloverPreview, YearlyRollover } from '../core/models';
import { LocalDatePipe } from '../shared/local-date.pipe';
import { TranslatePipe } from '../shared/translate.pipe';
import { RolloverPreviewDialogComponent } from './people-dialogs.component';

/** The leave days of a new year, as a card of the admin area. */
@Component({
  selector: 'app-yearly-rollover',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatTableModule,
    LocalDatePipe,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header>
        <h2 mat-card-title>{{ 'Yearly leave rollover' | t }}</h2>
      </mat-card-header>
      <mat-card-content>
        <form class="inline-form" [formGroup]="rolloverForm" (ngSubmit)="previewRollover()">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Year' | t }}</mat-label>
            <input matInput type="number" min="2020" max="2100" formControlName="year" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Annual entitlement' | t }}</mat-label>
            <input matInput type="number" min="0" step="0.5" formControlName="annualEntitlement" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Carry-over cap' | t }}</mat-label>
            <input matInput type="number" min="0" step="0.5" formControlName="maxCarryOverDays" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Sick entitlement' | t }}</mat-label>
            <input matInput type="number" min="0" step="0.5" formControlName="sickEntitlement" />
          </mat-form-field>
          <button mat-flat-button type="submit">{{ 'Preview' | t }}</button>
        </form>
        @if (rollovers().length > 0) {
          <table mat-table [dataSource]="rollovers()" class="data-table">
            <ng-container matColumnDef="year">
              <th mat-header-cell *matHeaderCellDef>{{ 'Year' | t }}</th>
              <td mat-cell [attr.data-label]="'Year' | t" *matCellDef="let r">{{ r.year }}</td>
            </ng-container>
            <ng-container matColumnDef="employees">
              <th mat-header-cell *matHeaderCellDef>{{ 'Employees' | t }}</th>
              <td mat-cell [attr.data-label]="'Employees' | t" *matCellDef="let r">{{ r.employeesUpdated }}</td>
            </ng-container>
            <ng-container matColumnDef="rules">
              <th mat-header-cell *matHeaderCellDef>{{ 'Rules' | t }}</th>
              <td mat-cell [attr.data-label]="'Rules' | t" *matCellDef="let r">{{ '+{annual} annual (cap {cap}), {sick} sick' | t: { annual: r.annualEntitlement, cap: r.maxCarryOverDays, sick: r.sickEntitlement } }}</td>
            </ng-container>
            <ng-container matColumnDef="executedAt">
              <th mat-header-cell *matHeaderCellDef>{{ 'Completed' | t }}</th>
              <td mat-cell [attr.data-label]="'Completed' | t" *matCellDef="let r">{{ r.executedAt | localDate: 'time' }}</td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="rolloverColumns"></tr>
            <tr mat-row *matRowDef="let row; columns: rolloverColumns"></tr>
          </table>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .inline-form {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
      margin-bottom: 16px;
    }
  `
})
export class YearlyRolloverComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly i18n = inject(I18nStore);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);

  readonly rollovers = signal<YearlyRollover[]>([]);
  readonly rolloverColumns = ['year', 'employees', 'rules', 'executedAt'];
  readonly rolloverForm = this.fb.nonNullable.group({
    year: [new Date().getFullYear() + 1, [Validators.required, Validators.min(2020), Validators.max(2100)]],
    annualEntitlement: [10, [Validators.required, Validators.min(0)]],
    maxCarryOverDays: [5, [Validators.required, Validators.min(0)]],
    sickEntitlement: [5, [Validators.required, Validators.min(0)]]
  });

  ngOnInit(): void {
    this.load().catch(() => undefined);
    this.suggestPolicy().catch(() => undefined);
  }

  private async load(): Promise<void> {
    const { data } = await firstValueFrom(this.http.get<ApiResponse<YearlyRollover[]>>(`${API_BASE_URL}/api/admin/rollovers`));
    this.rollovers.set(data ?? []);
  }

  /** The days of the leave policy, until somebody writes others. */
  private async suggestPolicy(): Promise<void> {
    const { data } = await firstValueFrom(this.http.get<ApiResponse<LeavePolicy>>(`${API_BASE_URL}/api/leave-policy`));
    if (data && this.rolloverForm.pristine) {
      this.rolloverForm.patchValue({ annualEntitlement: data.defaultAnnualDays, sickEntitlement: data.defaultSickDays });
    }
  }

  async previewRollover(): Promise<void> {
    if (this.rolloverForm.invalid) {
      return;
    }

    try {
      const response = await firstValueFrom(
        this.http.post<ApiResponse<RolloverPreview>>(`${API_BASE_URL}/api/admin/rollover/preview`, this.rolloverForm.getRawValue())
      );
      const confirmed = await firstValueFrom(
        this.dialog.open<RolloverPreviewDialogComponent, RolloverPreview, boolean>(
          RolloverPreviewDialogComponent, { data: response.data, width: '900px', maxWidth: '95vw' }).afterClosed()
      );
      if (confirmed) {
        await this.runRollover();
      }
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Rollover failed'), this.i18n.t('Close'), { duration: 8000 });
    }
  }

  private async runRollover(): Promise<void> {
    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<YearlyRollover>>(`${API_BASE_URL}/api/admin/rollover`, this.rolloverForm.getRawValue())
      );
      if (res.data) {
        this.snackBar.open(this.i18n.t('Rollover for {year} updated {count} employees', { year: res.data.year, count: res.data.employeesUpdated }), this.i18n.t('Close'), { duration: 3500 });
        await this.load();
      }
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Rollover failed'), this.i18n.t('Close'), { duration: 8000 });
    }
  }
}
