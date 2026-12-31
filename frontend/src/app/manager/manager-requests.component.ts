import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { LeaveRequestStore } from '../core/leave-request.store';
import { ApiResponse, LeaveRequest, LeaveStatus, LeaveType, ManagerDelegation } from '../core/models';
import { TeamStore } from '../core/team.store';
import { LeavePeriodPipe } from '../shared/leave-period.pipe';
import { LeaveStatusPipe } from '../shared/leave-status.pipe';
import { LeaveTypeComponent } from '../shared/leave-type.component';
import { ListStateComponent } from '../shared/list-state.component';
import { SkeletonComponent } from '../shared/skeleton.component';
import { RejectDialogComponent } from './reject-dialog.component';

@Component({
  selector: 'app-manager-requests',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatSnackBarModule,
    MatTableModule,
    LeavePeriodPipe,
    LeaveStatusPipe,
    LeaveTypeComponent,
    ListStateComponent,
    SkeletonComponent
  ],
  template: `
    <section class="content-layout single">
      <h1 class="page-title">Team requests</h1>
      <mat-card>
        <mat-card-header><h2 mat-card-title>Team limit</h2></mat-card-header>
        <mat-card-content>
          @if (team.limitLoading()) {
            <span class="cdk-visually-hidden" role="status">Loading…</span>
            <div class="team-limit" aria-hidden="true">
              <div class="limit-field"><app-skeleton height="56px" /><app-skeleton class="hint" width="80%" height="12px" /><app-skeleton class="hint" width="20%" height="12px" /></div>
              <app-skeleton class="save" width="78px" height="40px" round />
            </div>
          } @else if (team.limit() === undefined) {
            <app-list-state failed (retry)="loadLimit()" />
          } @else {
            <form class="team-limit" (submit)="saveLimit($event)">
              <mat-form-field appearance="outline" subscriptSizing="dynamic">
                <mat-label>People away per day</mat-label>
                <input matInput type="number" min="1" max="1000" step="1" placeholder="No limit" [formControl]="limit" />
                <mat-hint>Empty for no limit. Sick leave and weekends do not count.</mat-hint>
                <mat-error>1 to 1000, or empty for no limit</mat-error>
              </mat-form-field>
              <button mat-flat-button type="submit">Save</button>
            </form>
          }
        </mat-card-content>
      </mat-card>
      <mat-card>
        <mat-card-header><h2 mat-card-title>Approval delegation</h2></mat-card-header>
        <mat-card-content>
          <form class="filters" [formGroup]="delegationForm" (ngSubmit)="addDelegation()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Delegate manager username</mat-label>
              <input matInput formControlName="delegateUsername" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>From</mat-label>
              <input matInput type="date" formControlName="startDate" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>To</mat-label>
              <input matInput type="date" formControlName="endDate" />
            </mat-form-field>
            <button mat-flat-button type="submit">Delegate</button>
          </form>
          @for (d of delegations(); track d.id) {
            <div class="row-actions">
              <span>{{ d.delegateUsername }} ({{ d.startDate }} to {{ d.endDate }})</span>
              <button mat-button class="danger" (click)="revokeDelegation(d)">Revoke</button>
            </div>
          }
        </mat-card-content>
      </mat-card>
      <mat-card>
        <mat-card-header><h2 mat-card-title>Team leave requests</h2></mat-card-header>
        <mat-card-content>
          <div class="filters">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Status</mat-label>
              <mat-select [value]="statusFilter" (selectionChange)="setStatusFilter($event.value)">
                <mat-option value="Pending">Pending</mat-option>
                <mat-option value="">All</mat-option>
                <mat-option value="Approved">Approved</mat-option>
                <mat-option value="Rejected">Rejected</mat-option>
                <mat-option value="Cancelled">Cancelled</mat-option>
                <mat-option value="Expired">Expired</mat-option>
              </mat-select>
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>Type</mat-label>
              <mat-select [value]="typeFilter" (selectionChange)="setTypeFilter($event.value)">
                <mat-option value="">All</mat-option>
                <mat-option value="Annual">Annual</mat-option>
                <mat-option value="Sick">Sick</mat-option>
                <mat-option value="Personal">Personal</mat-option>
              </mat-select>
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>From</mat-label>
              <input matInput type="date" [value]="dateFromFilter" (change)="setDateFromFilter($any($event.target).value)" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>To</mat-label>
              <input matInput type="date" [value]="dateToFilter" (change)="setDateToFilter($any($event.target).value)" />
            </mat-form-field>
          </div>
          @if (store.currentRequests().length > 0) {
            <table mat-table [dataSource]="store.currentRequests()" class="data-table">
              <ng-container matColumnDef="employee">
                <th mat-header-cell *matHeaderCellDef>Employee</th>
                <td mat-cell data-label="Employee" *matCellDef="let request"><strong>{{ request.employeeName }}</strong></td>
              </ng-container>
              <ng-container matColumnDef="leaveType">
                <th mat-header-cell *matHeaderCellDef>Type</th>
                <td mat-cell data-label="Type" *matCellDef="let request"><app-leave-type [type]="request.leaveType" /></td>
              </ng-container>
              <ng-container matColumnDef="dates">
                <th mat-header-cell *matHeaderCellDef>Dates</th>
                <td mat-cell data-label="Dates" *matCellDef="let request">{{ request | leavePeriod }}</td>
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
                  @if (request.status === 'Pending') {
                    <div class="row-actions">
                      <button mat-flat-button (click)="approve(request)">Approve</button>
                      <button mat-stroked-button class="danger" (click)="reject(request)">Reject</button>
                    </div>
                  } @else {
                    <span>{{ request.status | leaveStatus }}</span>
                  }
                </td>
              </ng-container>

              <tr mat-header-row *matHeaderRowDef="columns"></tr>
              <tr mat-row *matRowDef="let row; columns: columns"></tr>
            </table>
          }
          <app-list-state
            [loading]="store.loading()"
            [loadingMore]="store.loadingMore()"
            [columns]="columnNames"
            [failed]="store.loadFailed()"
            [empty]="store.currentRequests().length === 0"
            icon="task_alt"
            text="Nothing is waiting for you."
            (retry)="load()" />
          @if (store.nextCursor() && !store.loadingMore()) {
            <button mat-button (click)="store.loadMore()">Load more</button>
          }
        </mat-card-content>
      </mat-card>
    </section>
  `,
  styles: `
    .limit-field {
      flex: 0 1 360px;
    }

    .hint {
      margin-top: 5px;
    }

    .save {
      align-self: start;
      margin-top: 8px;
    }

    .filters {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      margin-bottom: 12px;
    }

    .filters mat-form-field {
      flex: 0 1 180px;
    }
  `
})
export class ManagerRequestsComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  readonly store = inject(LeaveRequestStore);
  readonly team = inject(TeamStore);
  readonly delegations = signal<ManagerDelegation[]>([]);
  readonly delegationForm = this.fb.nonNullable.group({
    delegateUsername: ['', Validators.required],
    startDate: ['', Validators.required],
    endDate: ['', Validators.required]
  });
  readonly limit = new FormControl<number | null>(null, [
    Validators.min(1),
    Validators.max(1000),
    Validators.pattern(/^\d*$/)
  ]);
  readonly columns = ['employee', 'leaveType', 'dates', 'days', 'reason', 'actions'];
  readonly columnNames = ['Employee', 'Type', 'Dates', 'Days', 'Reason', ''];

  ngOnInit(): void {
    void this.load();
    void this.loadLimit();
    void this.loadDelegations();
  }

  async loadDelegations(): Promise<void> {
    try {
      const res = await firstValueFrom(
        this.http.get<ApiResponse<ManagerDelegation[]>>(`${API_BASE_URL}/api/team/delegations`)
      );
      this.delegations.set(res.data ?? []);
    } catch {
      // Optional section
    }
  }

  async addDelegation(): Promise<void> {
    if (this.delegationForm.invalid) {
      return;
    }

    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<ManagerDelegation>>(`${API_BASE_URL}/api/team/delegations`, this.delegationForm.getRawValue())
      );
      if (res.data) {
        this.delegations.update((list) => [res.data!, ...list]);
        this.delegationForm.reset({ delegateUsername: '', startDate: '', endDate: '' });
        this.snackBar.open('Delegation created', 'Close', { duration: 2500 });
      }
    } catch (error) {
      const msg = error instanceof HttpErrorResponse && error.error?.message ? error.error.message : 'Delegation failed';
      this.snackBar.open(msg, 'Close', { duration: 3000 });
    }
  }

  async revokeDelegation(delegation: ManagerDelegation): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API_BASE_URL}/api/team/delegations/${delegation.id}`));
      this.delegations.update((list) => list.filter((d) => d.id !== delegation.id));
      this.snackBar.open('Delegation revoked', 'Close', { duration: 2500 });
    } catch {
      this.snackBar.open('Could not revoke delegation', 'Close', { duration: 2500 });
    }
  }

  async loadLimit(): Promise<void> {
    this.limit.setValue(this.team.limit() ?? null);
    await this.team.loadLimit().catch(() => undefined);
    // Not over what the manager typed meanwhile
    if (this.limit.pristine) {
      this.limit.setValue(this.team.limit() ?? null);
    }
  }

  statusFilter: LeaveStatus | '' = 'Pending';
  typeFilter: LeaveType | '' = '';
  dateFromFilter = '';
  dateToFilter = '';

  setStatusFilter(value: LeaveStatus | ''): void {
    this.statusFilter = value;
    void this.load();
  }

  setTypeFilter(value: LeaveType | ''): void {
    this.typeFilter = value;
    void this.load();
  }

  setDateFromFilter(value: string): void {
    this.dateFromFilter = value;
    void this.load();
  }

  setDateToFilter(value: string): void {
    this.dateToFilter = value;
    void this.load();
  }

  load(): Promise<void> {
    const params: Record<string, string> = {};
    if (this.statusFilter) {
      params['status'] = this.statusFilter;
    }
    if (this.typeFilter) {
      params['leaveType'] = this.typeFilter;
    }
    if (this.dateFromFilter) {
      params['dateFrom'] = this.dateFromFilter;
    }
    if (this.dateToFilter) {
      params['dateTo'] = this.dateToFilter;
    }
    return this.store.load(params);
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
    const reason = await firstValueFrom(this.dialog.open(RejectDialogComponent, { data: request, width: '480px' }).afterClosed());
    if (!reason) {
      return;
    }

    const ok = await this.store.reject(request, reason);
    this.snackBar.open(ok ? 'Request rejected' : this.store.lastError() ?? 'Reject failed', 'Close', { duration: 2500 });
  }
}
