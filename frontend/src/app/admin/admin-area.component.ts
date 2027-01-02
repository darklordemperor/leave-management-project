import { Component } from '@angular/core';
import { MatTabsModule } from '@angular/material/tabs';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Text } from '../core/i18n.store';
import { TranslatePipe } from '../shared/translate.pipe';

const TABS: { path: string; label: Text }[] = [
  { path: '/admin/users', label: 'People' },
  { path: '/admin/users/rules', label: 'Rules' },
  { path: '/admin/users/reports', label: 'Reports' },
  { path: '/admin/users/system', label: 'System' }
];

/** The admin area of HR. Every tab is a page of its own, and loads only what it shows. */
@Component({
  selector: 'app-admin-area',
  imports: [MatTabsModule, RouterLink, RouterLinkActive, RouterOutlet, TranslatePipe],
  template: `
    <section class="content-layout single">
      <h1 class="page-title">{{ 'Administration' | t }}</h1>
      <nav mat-tab-nav-bar mat-stretch-tabs="false" [tabPanel]="panel" [attr.aria-label]="'Administration' | t">
        @for (tab of tabs; track tab.path) {
          <a
            mat-tab-link
            [routerLink]="tab.path"
            routerLinkActive
            #link="routerLinkActive"
            [routerLinkActiveOptions]="{ exact: true }"
            [active]="link.isActive">{{ tab.label | t }}</a>
        }
      </nav>
      <mat-tab-nav-panel #panel>
        <router-outlet />
      </mat-tab-nav-panel>
    </section>
  `
})
export class AdminAreaComponent {
  readonly tabs = TABS;
}
