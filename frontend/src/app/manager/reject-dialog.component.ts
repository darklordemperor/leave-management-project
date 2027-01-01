import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { LeaveRequest } from '../core/models';
import { LeavePeriodPipe } from '../shared/leave-period.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

/** Who asks, and for which days. */
export type RejectDialogData = Pick<LeaveRequest, 'employeeName' | 'startDate' | 'endDate'>;

@Component({
  selector: 'app-reject-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule, LeavePeriodPipe, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Reject request' | t }}</h2>
    <form [formGroup]="form" (ngSubmit)="confirm()">
      <mat-dialog-content>
        <p>{{ request.employeeName }}, {{ request | leavePeriod }}</p>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Rejection reason' | t }}</mat-label>
          <textarea matInput rows="4" maxlength="1000" formControlName="rejectionReason"></textarea>
          <mat-hint>{{ 'At least 10 characters' | t }}</mat-hint>
          <mat-hint align="end">{{ form.controls.rejectionReason.value.length }} / 1000</mat-hint>
          <mat-error>{{ 'Reason must be at least 10 characters' | t }}</mat-error>
        </mat-form-field>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" mat-dialog-close>{{ 'Keep it' | t }}</button>
        <button mat-flat-button type="submit" class="danger">{{ 'Reject' | t }}</button>
      </mat-dialog-actions>
    </form>
  `,
  styles: `
    form {
      gap: 0;
    }

    p {
      margin: 0 0 16px;
    }

    mat-form-field {
      width: 100%;
    }
  `
})
export class RejectDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly dialogRef = inject(MatDialogRef<RejectDialogComponent>);
  readonly request = inject<RejectDialogData>(MAT_DIALOG_DATA);
  readonly form = this.fb.nonNullable.group({
    rejectionReason: ['', [Validators.required, Validators.minLength(10)]]
  });

  confirm(): void {
    if (this.form.valid) {
      this.dialogRef.close(this.form.controls.rejectionReason.value);
    }
  }
}
