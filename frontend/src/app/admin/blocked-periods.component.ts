import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormGroupDirective, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { DepartmentStore } from '../core/department.store';
import { I18nStore, Text } from '../core/i18n.store';
import { ApiResponse, BlockedPeriod } from '../core/models';
import { LeavePeriodPipe } from '../shared/leave-period.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

const URL = `${API_BASE_URL}/api/blocked-periods`;

/** Days on which nobody can take planned leave, as a card of the admin area. */
@Component({
  selector: 'app-blocked-periods',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatTableModule,
    LeavePeriodPipe,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header><h2 mat-card-title>{{ 'Days without leave' | t }}</h2></mat-card-header>
      <mat-card-content>
        <form #directive="ngForm" [formGroup]="form" (ngSubmit)="add(directive)">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'From' | t }}</mat-label>
            <input matInput type="date" formControlName="startDate" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'To' | t }}</mat-label>
            <input matInput type="date" formControlName="endDate" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'For whom' | t }}</mat-label>
            <mat-select formControlName="department">
              <mat-option value="">{{ 'Everybody' | t }}</mat-option>
              @for (department of departments.departments(); track department.id) {
                <mat-option [value]="department.name">{{ department.name }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Why (employees see it)' | t }}</mat-label>
            <input matInput maxlength="150" formControlName="reason" />
          </mat-form-field>
          <button mat-flat-button type="submit">{{ 'Block these days' | t }}</button>
        </form>
        <p class="muted">{{ 'Sick leave is always possible, and leave that was asked for before stays.' | t }}</p>
        @if (periods().length > 0) {
          <table mat-table [dataSource]="periods()" class="data-table">
            <ng-container matColumnDef="dates">
              <th mat-header-cell *matHeaderCellDef>{{ 'Days' | t }}</th>
              <td mat-cell [attr.data-label]="'Days' | t" *matCellDef="let period">{{ period | leavePeriod }}</td>
            </ng-container>
            <ng-container matColumnDef="department">
              <th mat-header-cell *matHeaderCellDef>{{ 'For whom' | t }}</th>
              <td mat-cell [attr.data-label]="'For whom' | t" *matCellDef="let period">{{ period.department ?? ('Everybody' | t) }}</td>
            </ng-container>
            <ng-container matColumnDef="reason">
              <th mat-header-cell *matHeaderCellDef>{{ 'Why' | t }}</th>
              <td mat-cell [attr.data-label]="'Why' | t" *matCellDef="let period">{{ period.reason }}</td>
            </ng-container>
            <ng-container matColumnDef="actions">
              <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">{{ 'Actions' | t }}</span></th>
              <td mat-cell *matCellDef="let period">
                <button mat-button class="danger" [attr.aria-label]="'Allow leave again: {reason}' | t: { reason: period.reason }" (click)="remove(period)">{{ 'Allow leave again' | t }}</button>
              </td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="columns"></tr>
            <tr mat-row *matRowDef="let row; columns: columns"></tr>
          </table>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    form {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
      margin-bottom: 8px;
    }
  `
})
export class BlockedPeriodsComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);
  readonly departments = inject(DepartmentStore);

  readonly columns = ['dates', 'department', 'reason', 'actions'];
  readonly periods = signal<BlockedPeriod[]>([]);
  readonly form = inject(FormBuilder).nonNullable.group({
    startDate: ['', Validators.required],
    endDate: ['', Validators.required],
    department: [''],
    reason: ['', [Validators.required, Validators.pattern(/\S/)]]
  });

  ngOnInit(): void {
    this.load().catch(() => undefined);
  }

  async add(directive: FormGroupDirective): Promise<void> {
    if (this.form.invalid) {
      return;
    }

    const { department, reason, ...days } = this.form.getRawValue();
    await this.change(async () => {
      await firstValueFrom(this.http.post(URL, { ...days, department: department || null, reason: reason.trim() }));
      directive.resetForm();
    }, 'These days are blocked now');
  }

  async remove({ id }: BlockedPeriod): Promise<void> {
    await this.change(() => firstValueFrom(this.http.delete(`${URL}/${id}`)), 'Leave is possible again');
  }

  private async load(): Promise<void> {
    this.periods.set((await firstValueFrom(this.http.get<ApiResponse<BlockedPeriod[]>>(URL))).data ?? []);
  }

  private async change(work: () => Promise<unknown>, done: Text): Promise<void> {
    try {
      await work();
      this.snackBar.open(this.i18n.t(done), this.i18n.t('Close'), { duration: 2500 });
      await this.load();
    } catch (error) {
      this.snackBar.open(this.i18n.apiError(error, 'Something went wrong'), this.i18n.t('Close'), { duration: 4000 });
    }
  }
}
