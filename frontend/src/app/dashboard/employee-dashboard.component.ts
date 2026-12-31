import { Component, computed, inject, OnInit, resource } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { LeaveRequestStore } from '../core/leave-request.store';
import { TeamStore } from '../core/team.store';
import { toDateOnly } from '../shared/date-only';
import { LeaveRowComponent } from '../shared/leave-row.component';
import { ListStateComponent } from '../shared/list-state.component';
import { StatComponent } from './stat.component';
import { TranslatePipe } from '../shared/translate.pipe';

@Component({
  selector: 'app-employee-dashboard',
  imports: [RouterLink, MatButtonModule, MatCardModule, LeaveRowComponent, ListStateComponent, StatComponent, TranslatePipe],
  template: `
    <div class="stats">
      <app-stat icon="beach_access" [label]="'annual days left' | t" [value]="team.availability()?.annualDaysLeft" [loading]="team.availabilityLoading()" />
      <app-stat icon="medical_services" [label]="'sick days left' | t" [value]="team.availability()?.sickDaysLeft" [loading]="team.availabilityLoading()" />
      <app-stat icon="hourglass_top" [label]="'waiting for an answer' | t" [value]="waiting()" [loading]="page.isLoading()" />
    </div>
    <mat-card>
      <mat-card-header>
        <h2 mat-card-title>{{ 'Upcoming leave' | t }}</h2>
        <a mat-flat-button class="header-action" routerLink="/employee/leave">{{ 'Request leave' | t }}</a>
      </mat-card-header>
      <mat-card-content>
        @for (request of upcoming(); track request.id) {
          <app-leave-row [request]="request" />
        }
        <app-list-state
          [loading]="page.isLoading()"
          [failed]="!!page.error()"
          [empty]="upcoming()?.length === 0"
          icon="event_available"
          [text]="'No leave planned.' | t"
          (retry)="page.reload()" />
      </mat-card-content>
    </mat-card>
  `
})
export class EmployeeDashboardComponent implements OnInit {
  private readonly leave = inject(LeaveRequestStore);
  readonly team = inject(TeamStore);

  readonly page = resource({ loader: () => this.leave.fetchPage({ dateFrom: toDateOnly(new Date()) }) });
  /** The next one first. Null as long as it is not known. */
  readonly upcoming = computed(() => this.page.hasValue()
    ? this.page.value().items
      .filter(({ status }) => status === 'Pending' || status === 'Approved')
      .sort((a, b) => a.startDate.localeCompare(b.startDate))
    : null);
  readonly waiting = computed(() => this.upcoming()?.filter(({ status }) => status === 'Pending').length);

  ngOnInit(): void {
    void this.team.loadAvailability().catch(() => undefined);
  }
}
