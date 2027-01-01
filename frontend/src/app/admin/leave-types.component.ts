import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { LeaveTypeStore } from '../core/leave-type.store';
import { LeaveTypeRules } from '../core/models';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

const days = [Validators.min(0), Validators.max(365)];

/** Adds and changes the leave types of HR, as a card of the admin area. */
@Component({
  selector: 'app-leave-types',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSnackBarModule,
    MatTableModule,
    LeaveTypeNamePipe,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header>
        <h2 mat-card-title>{{ 'Leave types' | t }}</h2>
      </mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="save()">
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'English name' | t }}</mat-label>
            <input matInput maxlength="40" formControlName="name" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Thai name' | t }}</mat-label>
            <input matInput maxlength="100" formControlName="thaiName" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Days per year' | t }}</mat-label>
            <input matInput type="number" min="0" max="365" step="0.5" formControlName="defaultDays" />
            @if (!editing()) {
              <mat-hint>{{ 'Empty for no balance' | t }}</mat-hint>
            }
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Notice (days)' | t }}</mat-label>
            <input matInput type="number" min="0" max="365" formControlName="minNoticeDays" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Needs a file from (days)' | t }}</mat-label>
            <input matInput type="number" min="0" max="365" step="0.5" formControlName="attachmentThresholdDays" />
            <mat-hint>{{ '0 for never' | t }}</mat-hint>
          </mat-form-field>
          <mat-checkbox formControlName="countsForTeamLimit">{{ 'Takes a place of the team limit' | t }}</mat-checkbox>
          @if (editing()) {
            <mat-checkbox formControlName="isActive">{{ 'Employees can ask for it' | t }}</mat-checkbox>
          }
          <button mat-flat-button type="submit">{{ (editing() ? 'Save leave type' : 'Add leave type') | t }}</button>
          @if (editing()) {
            <button mat-button type="button" (click)="edit(null)">{{ 'Cancel' | t }}</button>
          }
        </form>
        <p class="muted">
          @if (!editing()) {
            {{ 'Every employee gets the days at once. The English name cannot change later.' | t }}
          }
          {{ 'Annual, sick, personal, and compensatory leave follow the leave policy above.' | t }}
        </p>

        <table mat-table [dataSource]="store.types()" class="data-table">
          <ng-container matColumnDef="name">
            <th mat-header-cell *matHeaderCellDef>{{ 'Name' | t }}</th>
            <td mat-cell [attr.data-label]="'Name' | t" *matCellDef="let type">
              {{ type.name | leaveType }}
              @if (!type.isActive) {
                <span class="badge-muted">({{ 'Hidden' | t }})</span>
              }
            </td>
          </ng-container>
          <ng-container matColumnDef="days">
            <th mat-header-cell *matHeaderCellDef>{{ 'Days per year' | t }}</th>
            <td mat-cell [attr.data-label]="'Days per year' | t" *matCellDef="let type">{{ type.defaultDays ?? ('No balance' | t) }}</td>
          </ng-container>
          <ng-container matColumnDef="notice">
            <th mat-header-cell *matHeaderCellDef>{{ 'Notice (days)' | t }}</th>
            <td mat-cell [attr.data-label]="'Notice (days)' | t" *matCellDef="let type">{{ type.minNoticeDays || '-' }}</td>
          </ng-container>
          <ng-container matColumnDef="file">
            <th mat-header-cell *matHeaderCellDef>{{ 'Needs a file from (days)' | t }}</th>
            <td mat-cell [attr.data-label]="'Needs a file from (days)' | t" *matCellDef="let type">{{ type.attachmentThresholdDays || '-' }}</td>
          </ng-container>
          <ng-container matColumnDef="actions">
            <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">{{ 'Actions' | t }}</span></th>
            <td mat-cell *matCellDef="let type">
              @if (!type.builtIn) {
                <button mat-button (click)="edit(type)">{{ 'Edit' | t }}</button>
              }
            </td>
          </ng-container>
          <tr mat-header-row *matHeaderRowDef="columns"></tr>
          <tr mat-row *matRowDef="let row; columns: columns"></tr>
        </table>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    form {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      align-items: center;
      margin-bottom: 16px;
    }
  `
})
export class LeaveTypesComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);
  readonly store = inject(LeaveTypeStore);

  readonly columns = ['name', 'days', 'notice', 'file', 'actions'];
  /** The type in the form, or null for a new one. */
  readonly editing = signal<LeaveTypeRules | null>(null);

  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
    thaiName: ['', Validators.required],
    defaultDays: [null as number | null, days],
    minNoticeDays: [0, [Validators.required, ...days]],
    attachmentThresholdDays: [0, [Validators.required, ...days]],
    countsForTeamLimit: [true],
    isActive: [true]
  });

  ngOnInit(): void {
    this.store.load().catch(() => undefined);
  }

  edit(type: LeaveTypeRules | null): void {
    this.editing.set(type);
    this.form.reset(type ?? {});
    const { name, defaultDays } = this.form.controls;
    // Requests have the name, and a type keeps its kind
    if (type) {
      name.disable();
    } else {
      name.enable();
    }
    if (type && type.defaultDays === null) {
      defaultDays.disable();
    } else {
      defaultDays.enable();
    }
  }

  async save(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const url = `${API_BASE_URL}/api/leave-types`;
    const { name, isActive, ...rules } = this.form.getRawValue();
    const type = this.editing();
    try {
      await firstValueFrom(type
        ? this.http.put(`${url}/${encodeURIComponent(type.name)}`, { ...rules, isActive })
        : this.http.post(url, { ...rules, name }));
      this.edit(null);
      this.snackBar.open(this.i18n.t('Leave type saved'), this.i18n.t('Close'), { duration: 2500 });
      await this.store.load();
    } catch (error) {
      const message = error instanceof HttpErrorResponse && error.error?.message
        ? this.i18n.fromApi(error.error.message)
        : this.i18n.t('Failed to save the leave type');
      this.snackBar.open(message, this.i18n.t('Close'), { duration: 4000 });
    }
  }
}
