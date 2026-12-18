import { Routes } from '@angular/router';
import { AdminComponent } from './admin.component';
import { AdminDataComponent } from './data/admin-data.component';
import { AdminDatabaseComponent } from './database/admin-database.component';
import { AdminJobsComponent } from './jobs/admin-jobs.component';
import { AdminServerComponent } from './server/admin-server.component';
import { AdminUsersComponent } from './users/admin-users.component';

export const adminRoutes: Routes = [
  {
    path: '',
    component: AdminComponent,
    children: [
      { path: 'benutzer', component: AdminUsersComponent },
      { path: 'daten', component: AdminDataComponent },
      { path: 'laeufe', component: AdminJobsComponent },
      { path: 'server', component: AdminServerComponent },
      { path: 'datenbank', component: AdminDatabaseComponent },
      { path: '**', redirectTo: 'benutzer' },
    ],
  },
];
