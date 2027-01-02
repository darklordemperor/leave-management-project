import { Component } from '@angular/core';
import { BlockedPeriodsComponent } from './blocked-periods.component';
import { LeavePolicyComponent } from './leave-policy.component';
import { LeaveTypesComponent } from './leave-types.component';
import { PublicHolidaysComponent } from './public-holidays.component';
import { YearlyRolloverComponent } from './yearly-rollover.component';

/** The tab with the rules for leave. */
@Component({
  selector: 'app-admin-rules',
  imports: [BlockedPeriodsComponent, LeavePolicyComponent, LeaveTypesComponent, PublicHolidaysComponent, YearlyRolloverComponent],
  template: `
    <div class="content-layout single">
      <app-leave-policy />
      <app-leave-types />
      <app-public-holidays />
      <app-blocked-periods />
      <app-yearly-rollover />
    </div>
  `
})
export class AdminRulesComponent {}
