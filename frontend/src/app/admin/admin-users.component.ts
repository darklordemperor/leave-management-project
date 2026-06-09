import { Component } from '@angular/core';
import { MatCardModule } from '@angular/material/card';

@Component({
  selector: 'app-admin-users',
  imports: [MatCardModule],
  template: `
    <section class="content-layout single">
      <mat-card>
        <mat-card-title>Users</mat-card-title>
        <mat-card-content>User management surface is ready for the admin API section.</mat-card-content>
      </mat-card>
    </section>
  `
})
export class AdminUsersComponent {}
