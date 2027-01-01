import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { ApiResponse, ManagerDelegation } from '../core/models';
import { TeamStore } from '../core/team.store';
import { LeaveDecisionsComponent } from '../shared/leave-decisions.component';
import { LeavePeriodPipe } from '../shared/leave-period.pipe';
import { ListStateComponent } from '../shared/list-state.component';
import { OvertimeDecisionsComponent } from '../shared/overtime-decisions.component';
import { SkeletonComponent } from '../shared/skeleton.component';
import { TranslatePipe } from '../shared/translate.pipe';

@Component({
  selector: 'app-manager-requests',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatSnackBarModule,
    LeaveDecisionsComponent,
    LeavePeriodPipe,
    ListStateComponent,
    OvertimeDecisionsComponent,
    SkeletonComponent,
    TranslatePipe
  ],
  template: `
    <section class="content-layout single">
      <h1 class="page-title">{{ 'Team requests' | t }}</h1>
      <mat-card>
        <mat-card-header><h2 mat-card-title>{{ 'Team limit' | t }}</h2></mat-card-header>
        <mat-card-content>
          @if (team.limitLoading()) {
            <span class="cdk-visually-hidden" role="status">{{ 'Loading…' | t }}</span>
            <div class="team-limit" aria-hidden="true">
              <div class="limit-field"><app-skeleton height="56px" /><app-skeleton class="hint" width="80%" height="12px" /><app-skeleton class="hint" width="20%" height="12px" /></div>
              <app-skeleton class="save" width="78px" height="40px" round />
            </div>
          } @else if (team.limit() === undefined) {
            <app-list-state failed (retry)="loadLimit()" />
          } @else {
            <form class="team-limit" (submit)="saveLimit($event)">
              <mat-form-field appearance="outline" subscriptSizing="dynamic">
                <mat-label>{{ 'People away per day' | t }}</mat-label>
                <input matInput type="number" min="1" max="1000" step="1" [placeholder]="'No limit' | t" [formControl]="limit" />
                <mat-hint>{{ 'Empty for no limit. Sick leave and weekends do not count.' | t }}</mat-hint>
                <mat-error>{{ '1 to 1000, or empty for no limit' | t }}</mat-error>
              </mat-form-field>
              <button mat-flat-button type="submit">{{ 'Save' | t }}</button>
            </form>
          }
        </mat-card-content>
      </mat-card>
      <mat-card>
        <mat-card-header><h2 mat-card-title>{{ 'Approval delegation' | t }}</h2></mat-card-header>
        <mat-card-content>
          <form class="filters" [formGroup]="delegationForm" (ngSubmit)="addDelegation()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Delegate manager username' | t }}</mat-label>
              <input matInput formControlName="delegateUsername" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'From' | t }}</mat-label>
              <input matInput type="date" formControlName="startDate" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'To' | t }}</mat-label>
              <input matInput type="date" formControlName="endDate" />
            </mat-form-field>
            <button mat-flat-button type="submit">{{ 'Delegate' | t }}</button>
          </form>
          @for (d of delegations(); track d.id) {
            <div class="row-actions">
              <span>{{ d.delegateUsername }} ({{ d | leavePeriod }})</span>
              <button mat-button class="danger" (click)="revokeDelegation(d)">{{ 'Revoke' | t }}</button>
            </div>
          }
        </mat-card-content>
      </mat-card>
      <app-overtime-decisions />
      <app-leave-decisions />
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
  private readonly i18n = inject(I18nStore);
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly snackBar = inject(MatSnackBar);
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

  ngOnInit(): void {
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
        this.snackBar.open(this.i18n.t('Delegation created'), this.i18n.t('Close'), { duration: 2500 });
      }
    } catch (error) {
      const msg = error instanceof HttpErrorResponse && error.error?.message
        ? this.i18n.fromApi(error.error.message)
        : this.i18n.t('Delegation failed');
      this.snackBar.open(msg, this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async revokeDelegation(delegation: ManagerDelegation): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API_BASE_URL}/api/team/delegations/${delegation.id}`));
      this.delegations.update((list) => list.filter((d) => d.id !== delegation.id));
      this.snackBar.open(this.i18n.t('Delegation revoked'), this.i18n.t('Close'), { duration: 2500 });
    } catch {
      this.snackBar.open(this.i18n.t('Could not revoke delegation'), this.i18n.t('Close'), { duration: 2500 });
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

  async saveLimit(event: Event): Promise<void> {
    event.preventDefault();
    if (this.limit.invalid) {
      return;
    }

    const error = await this.team.saveLimit(this.limit.value);
    this.snackBar.open(error ?? this.i18n.t('Limit saved'), this.i18n.t('Close'), { duration: 2500 });
  }
}
