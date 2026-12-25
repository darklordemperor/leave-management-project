import { Component, inject, OnInit } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { LeaveRequestStore } from '../core/leave-request.store';
import { LeaveRequest } from '../core/models';
import { TeamStore } from '../core/team.store';
import { RejectDialogComponent } from './reject-dialog.component';

@Component({
  selector: 'app-manager-requests',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSnackBarModule,
    MatTableModule
  ],
  template: `
    <section class="content-layout single">
      <form class="team-limit" (submit)="saveLimit($event)">
        <mat-form-field appearance="outline">
          <mat-label>People away per day</mat-label>
          <input matInput type="number" min="1" max="1000" step="1" placeholder="No limit" [formControl]="limit" />
          <mat-hint>Empty for no limit. Sick leave and weekends do not count.</mat-hint>
          <mat-error>1 to 1000, or empty for no limit</mat-error>
        </mat-form-field>
        <button mat-flat-button type="submit" [disabled]="limit.invalid">Save</button>
      </form>
      <h1>Pending team requests</h1>
      <table mat-table [dataSource]="store.currentRequests()" class="data-table">
        <ng-container matColumnDef="employee">
          <th mat-header-cell *matHeaderCellDef>Employee</th>
          <td mat-cell data-label="Employee" *matCellDef="let request"><strong>{{ request.employeeName }}</strong></td>
        </ng-container>
        <ng-container matColumnDef="leaveType">
          <th mat-header-cell *matHeaderCellDef>Type</th>
          <td mat-cell data-label="Type" *matCellDef="let request">{{ request.leaveType }}</td>
        </ng-container>
        <ng-container matColumnDef="dates">
          <th mat-header-cell *matHeaderCellDef>Dates</th>
          <td mat-cell data-label="Dates" *matCellDef="let request">{{ request.startDate }} to {{ request.endDate }}</td>
        </ng-container>
        <ng-container matColumnDef="days">
          <th mat-header-cell *matHeaderCellDef>Days</th>
          <td mat-cell data-label="Days" *matCellDef="let request">{{ request.days }}</td>
        </ng-container>
        <ng-container matColumnDef="reason">
          <th mat-header-cell *matHeaderCellDef>Reason</th>
          <td mat-cell data-label="Reason" *matCellDef="let request">{{ request.reason }}</td>
        </ng-container>
        <ng-container matColumnDef="actions">
          <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">Actions</span></th>
          <td mat-cell *matCellDef="let request">
            <div class="row-actions">
              <button mat-button (click)="approve(request)">Approve</button>
              <button mat-button (click)="reject(request)">Reject</button>
            </div>
          </td>
        </ng-container>

        <tr mat-header-row *matHeaderRowDef="columns"></tr>
        <tr mat-row *matRowDef="let row; columns: columns"></tr>
      </table>
      @if (store.nextCursor()) {
        <button mat-button (click)="store.loadMore()">Load more</button>
      }
    </section>
  `
})
export class ManagerRequestsComponent implements OnInit {
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  readonly store = inject(LeaveRequestStore);
  private readonly team = inject(TeamStore);
  readonly limit = new FormControl<number | null>(null, [
    Validators.min(1),
    Validators.max(1000),
    Validators.pattern(/^\d*$/)
  ]);
  readonly columns = ['employee', 'leaveType', 'dates', 'days', 'reason', 'actions'];

  async ngOnInit(): Promise<void> {
    await Promise.all([this.store.load({ status: 'Pending' }), this.team.loadLimit()]);
    this.limit.setValue(this.team.limit());
  }

  async saveLimit(event: Event): Promise<void> {
    event.preventDefault();
    if (this.limit.invalid) {
      return;
    }

    const error = await this.team.saveLimit(this.limit.value);
    this.snackBar.open(error ?? 'Limit saved', 'Close', { duration: 2500 });
  }

  async approve(request: LeaveRequest): Promise<void> {
    const ok = await this.store.approveOptimistic(request);
    this.snackBar.open(ok ? 'Request approved' : this.store.lastError() ?? 'Approve failed', 'Close', { duration: 2500 });
  }

  async reject(request: LeaveRequest): Promise<void> {
    const reason = await firstValueFrom(this.dialog.open(RejectDialogComponent).afterClosed());
    if (!reason) {
      return;
    }

    const ok = await this.store.reject(request, reason);
    this.snackBar.open(ok ? 'Request rejected' : this.store.lastError() ?? 'Reject failed', 'Close', { duration: 2500 });
  }
}
