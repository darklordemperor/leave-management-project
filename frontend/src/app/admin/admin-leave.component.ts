import { Component } from '@angular/core';
import { LeaveDecisionsComponent } from '../shared/leave-decisions.component';
import { OvertimeDecisionsComponent } from '../shared/overtime-decisions.component';
import { TranslatePipe } from '../shared/translate.pipe';

/** Requests of people without a manager, and a look at all others. HR enters leave on the page of the users. */
@Component({
  selector: 'app-admin-leave',
  imports: [LeaveDecisionsComponent, OvertimeDecisionsComponent, TranslatePipe],
  template: `
    <section class="content-layout single">
      <h1 class="page-title">{{ 'Leave requests' | t }}</h1>
      <app-overtime-decisions />
      <app-leave-decisions hr />
    </section>
  `
})
export class AdminLeaveComponent {}
