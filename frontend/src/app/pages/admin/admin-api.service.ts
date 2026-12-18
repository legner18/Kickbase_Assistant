import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../../core/api-config';
import {
  AdminDataOverview,
  AdminJobRun,
  AdminJobsOverview,
  AdminServer,
  AdminUser,
  DbOverview,
  DbQueryResult,
  DbRows,
  DbRowsRequest,
} from './admin-models';

/** Endpunkte des Admin-Bereichs. Alle lesen nur aus der eigenen Datenbank, nichts davon fragt Kickbase. */
@Injectable({ providedIn: 'root' })
export class AdminApiService {
  private readonly http = inject(HttpClient);

  getUsers(): Promise<AdminUser[]> {
    return this.get('users');
  }

  approveUser(id: string): Promise<unknown> {
    return this.post(`users/${encodeURIComponent(id)}/approve`, {});
  }

  blockUser(id: string): Promise<unknown> {
    return this.post(`users/${encodeURIComponent(id)}/block`, {});
  }

  getData(): Promise<AdminDataOverview> {
    return this.get('data');
  }

  getJobs(): Promise<AdminJobsOverview> {
    return this.get('jobs');
  }

  getJobRuns(name: string): Promise<AdminJobRun[]> {
    return this.get(`jobs/${encodeURIComponent(name)}/runs`);
  }

  getServer(hours: number): Promise<AdminServer> {
    return this.get(`server?hours=${hours}`);
  }

  getTables(): Promise<DbOverview> {
    return this.get('database/tables');
  }

  getRows(table: string, request: DbRowsRequest): Promise<DbRows> {
    return this.post(`database/tables/${encodeURIComponent(table)}/rows`, request);
  }

  runQuery(sql: string): Promise<DbQueryResult> {
    return this.post('database/query', { sql });
  }

  private get<T>(path: string): Promise<T> {
    return firstValueFrom(this.http.get<T>(`${API_BASE_URL}/api/admin/${path}`));
  }

  private post<T>(path: string, body: unknown): Promise<T> {
    return firstValueFrom(this.http.post<T>(`${API_BASE_URL}/api/admin/${path}`, body));
  }
}
