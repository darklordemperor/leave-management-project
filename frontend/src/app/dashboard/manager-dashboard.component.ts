import { Component, computed, inject, OnInit, resource } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { LeaveRequestStore } from '../core/leave-request.store';
import { I18nStore } from '../core/i18n.store';
import { LeaveRequest, Page } from '../core/models';
import { TeamStore } from '../core/team.store';
import { toDateOnly } from '../shared/date-only';
import { LeaveRowComponent } from '../shared/leave-row.component';
import { ListStateComponent } from '../shared/list-state.component';
import { StatComponent } from './stat.component';
import { TranslatePipe } from '../shared/translate.pipe';

/** Only the first page is loaded, so there can be more. */
const count = ({ items, nextCursor }: Page<LeaveRequest>) => `${items.length}${nextCursor ? '+' : ''}`;

@Component({
  selector: 'app-manager-dashboard',
  imports: [RouterLink, MatButtonModule, MatCardModule, LeaveRowComponent, ListStateComponent, StatComponent, TranslatePipe],
  template: `
    <div class="stats">
      <app-stat icon="hourglass_top" [label]="'requests waiting for you' | t" [value]="waitingCount()" [loading]="pending.isLoading()" />
      <app-stat icon="flight_takeoff" [label]="'approved from today on' | t" [value]="awayCount()" [loading]="approved.isLoading()" />
      <app-stat icon="group_off" [label]="'may be away on the same day' | t" [value]="limit()" [loading]="team.limitLoading()" />
    </div>
    <div class="page-grid">
      <mat-card>
        <mat-card-header>
          <h2 mat-card-title>{{ 'Waiting for you' | t }}</h2>
          <a mat-flat-button class="header-action" routerLink="/manager/requests">{{ 'Review' | t }}</a>
        </mat-card-header>
        <mat-card-content>
          @for (request of waiting(); track request.id) {
            <app-leave-row [request]="request" showEmployee />
          }
          <app-list-state
            [loading]="pending.isLoading()"
            [failed]="!!pending.error()"
            [empty]="waiting()?.length === 0"
            icon="task_alt"
            [text]="'Nothing is waiting for you.' | t"
            (retry)="pending.reload()" />
        </mat-card-content>
      </mat-card>
      <mat-card>
        <mat-card-header><h2 mat-card-title>{{ 'Away next' | t }}</h2></mat-card-header>
        <mat-card-content>
          @for (request of away(); track request.id) {
            <app-leave-row [request]="request" showEmployee />
          }
          <app-list-state
            [loading]="approved.isLoading()"
            [failed]="!!approved.error()"
            [empty]="away()?.length === 0"
            icon="groups"
            [text]="'Nobody has approved leave.' | t"
            (retry)="approved.reload()" />
        </mat-card-content>
      </mat-card>
    </div>
  `
})
export class ManagerDashboardComponent implements OnInit {
  private readonly i18n = inject(I18nStore);
  private readonly leave = inject(LeaveRequestStore);
  readonly team = inject(TeamStore);

  readonly pending = resource({ loader: () => this.leave.fetchPage({ status: 'Pending' }) });
  readonly approved = resource({
    loader: () => this.leave.fetchPage({ status: 'Approved', dateFrom: toDateOnly(new Date()) })
  });
  readonly waiting = computed(() => this.pending.hasValue() ? this.pending.value().items.slice(0, 5) : null);
  readonly away = computed(() => this.approved.hasValue()
    ? [...this.approved.value().items].sort((a, b) => a.startDate.localeCompare(b.startDate)).slice(0, 5)
    : null);
  readonly waitingCount = computed(() => this.pending.hasValue() ? count(this.pending.value()) : null);
  readonly awayCount = computed(() => this.approved.hasValue() ? count(this.approved.value()) : null);

  readonly limit = computed(() => this.team.limit() === null ? this.i18n.t('No limit') : this.team.limit());

  ngOnInit(): void {
    void this.team.loadLimit().catch(() => undefined);
  }
}
