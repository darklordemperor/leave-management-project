import { Component, inject } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';

@Component({
  selector: 'app-reject-dialog',
  imports: [ReactiveFormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule],
  template: `
    <h2 mat-dialog-title>Reject request</h2>
    <mat-dialog-content>
      <form [formGroup]="form">
        <mat-form-field appearance="outline">
          <mat-label>Rejection reason</mat-label>
          <textarea matInput rows="4" maxlength="1000" formControlName="rejectionReason"></textarea>
          <mat-hint align="end">{{ form.controls.rejectionReason.value.length }} / 1000</mat-hint>
          <mat-error>Reason must be at least 10 characters</mat-error>
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancel</button>
      <button mat-flat-button class="danger" [disabled]="form.invalid" (click)="confirm()">Reject</button>
    </mat-dialog-actions>
  `
})
export class RejectDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly dialogRef = inject(MatDialogRef<RejectDialogComponent>);
  readonly form = this.fb.nonNullable.group({
    rejectionReason: ['', [Validators.required, Validators.minLength(10)]]
  });

  confirm(): void {
    this.dialogRef.close(this.form.controls.rejectionReason.value);
  }
}
