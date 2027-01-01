import { Component, computed, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { LeaveTypeStore } from '../core/leave-type.store';
import { HalfDayPart, LeaveRequest, LeaveType } from '../core/models';
import { toDateOnly } from '../shared/date-only';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

export interface EditLeaveResult {
  leaveType: LeaveType;
  startDate: string;
  endDate: string;
  reason: string;
  /** 0 for new leave. */
  version: number;
  halfDay: HalfDayPart;
}

/** A request to change, or the name of who HR enters leave for. */
export type EditLeaveData = { request: LeaveRequest } | { enterFor: string };

@Component({
  selector: 'app-edit-leave-dialog',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatDatepickerModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    LeaveTypeNamePipe,
    TranslatePipe
  ],
  template: `
    <h2 mat-dialog-title>{{ enterFor ? ('Enter leave for {name}' | t: { name: enterFor }) : ('Edit leave request' | t) }}</h2>
    <mat-dialog-content>
      @if (enterFor) {
        <p>{{ 'It is approved at once and uses their days. They get a notification.' | t }}</p>
      }
      <form [formGroup]="form" id="edit-leave-form" (ngSubmit)="save()">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Leave type' | t }}</mat-label>
          <mat-select formControlName="leaveType">
            @for (type of types(); track type.name) {
              <mat-option [value]="type.name">{{ type.name | leaveType }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Duration' | t }}</mat-label>
          <mat-select formControlName="halfDay">
            <mat-option value="Full">{{ 'Full day(s)' | t }}</mat-option>
            <mat-option value="Morning">{{ 'Half day (Morning)' | t }}</mat-option>
            <mat-option value="Afternoon">{{ 'Half day (Afternoon)' | t }}</mat-option>
          </mat-select>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Start date' | t }}</mat-label>
          <input matInput [matDatepicker]="startPicker" formControlName="startDate" />
          <mat-datepicker-toggle matIconSuffix [for]="startPicker"></mat-datepicker-toggle>
          <mat-datepicker #startPicker></mat-datepicker>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'End date' | t }}</mat-label>
          <input matInput [matDatepicker]="endPicker" [min]="form.controls.startDate.value" formControlName="endDate" />
          <mat-datepicker-toggle matIconSuffix [for]="endPicker"></mat-datepicker-toggle>
          <mat-datepicker #endPicker></mat-datepicker>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Reason' | t }}</mat-label>
          <textarea matInput rows="4" maxlength="1000" formControlName="reason"></textarea>
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Cancel' | t }}</button>
      <button mat-flat-button type="submit" form="edit-leave-form">{{ (enterFor ? 'Enter leave' : 'Save changes') | t }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    form {
      display: grid;
      gap: 12px;
      padding-top: 8px;
    }
  `
})
export class EditLeaveDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly dialogRef = inject(MatDialogRef<EditLeaveDialogComponent, EditLeaveResult>);
  private readonly data = inject<EditLeaveData>(MAT_DIALOG_DATA);
  readonly request = 'request' in this.data ? this.data.request : null;
  readonly enterFor = 'enterFor' in this.data ? this.data.enterFor : null;
  private readonly leaveTypes = inject(LeaveTypeStore);
  /** The request may keep a type that HR has hidden since. */
  readonly types = computed(() =>
    this.leaveTypes.types().filter((type) => type.isActive || type.name === this.request?.leaveType));

  readonly form = this.fb.nonNullable.group({
    leaveType: [this.request?.leaveType ?? 'Sick', Validators.required],
    halfDay: [(this.request?.halfDay ?? 'Full') as HalfDayPart, Validators.required],
    startDate: [this.request ? new Date(`${this.request.startDate}T00:00:00`) : new Date(), Validators.required],
    endDate: [this.request ? new Date(`${this.request.endDate}T00:00:00`) : new Date(), Validators.required],
    reason: [this.request?.reason ?? '', Validators.required]
  });

  save(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.getRawValue();
    const startDate = toDateOnly(value.startDate);
    this.dialogRef.close({
      leaveType: value.leaveType,
      startDate,
      endDate: value.halfDay === 'Full' ? toDateOnly(value.endDate) : startDate,
      reason: value.reason.trim(),
      version: this.request?.version ?? 0,
      halfDay: value.halfDay
    });
  }
}
