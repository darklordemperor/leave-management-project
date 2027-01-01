import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { LeaveRequest } from '../core/models';
import { LeavePeriodPipe } from '../shared/leave-period.pipe';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { TranslatePipe } from '../shared/translate.pipe';

/** Closes with the reason, or with nothing when the employee changed their mind. */
@Component({
  selector: 'app-request-cancellation-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule, LeavePeriodPipe, LeaveTypeNamePipe, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Ask to cancel approved leave' | t }}</h2>
    <form [formGroup]="form" (ngSubmit)="confirm()">
      <mat-dialog-content>
        <p>{{ request.leaveType | leaveType }}, {{ request | leavePeriod }}</p>
        <p>{{ 'Your manager decides. Until then the leave stays approved.' | t }}</p>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Reason' | t }}</mat-label>
          <textarea matInput rows="4" maxlength="1000" formControlName="reason"></textarea>
          <mat-hint align="end">{{ form.controls.reason.value.length }} / 1000</mat-hint>
          <mat-error>{{ 'Tell your manager why, in a few words' | t }}</mat-error>
        </mat-form-field>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" mat-dialog-close>{{ 'Keep it' | t }}</button>
        <button mat-flat-button type="submit" class="danger">{{ 'Ask to cancel' | t }}</button>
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
export class RequestCancellationDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly dialogRef = inject(MatDialogRef<RequestCancellationDialogComponent, string>);
  readonly request = inject<LeaveRequest>(MAT_DIALOG_DATA);
  readonly form = this.fb.nonNullable.group({
    // Not only spaces
    reason: ['', [Validators.required, Validators.pattern(/\S/)]]
  });

  confirm(): void {
    if (this.form.valid) {
      this.dialogRef.close(this.form.controls.reason.value.trim());
    }
  }
}
