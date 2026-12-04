import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Service } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { CreateWorkspace, Format, Paged, ProjectStatus, ProjectType, User, Workspace, WorkspaceFields, WorkspaceScope } from './models';

export interface WorkspaceFilter {
  readonly scope: WorkspaceScope;
  readonly trash?: boolean;
  readonly search?: string;
  readonly status?: ProjectStatus | null;
  readonly type?: ProjectType | null;
  readonly page?: number;
  readonly pageSize?: number;
}

function params(values: Record<string, string | number | boolean | null | undefined>): HttpParams {
  let result = new HttpParams();

  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== undefined && value !== '') {
      result = result.set(key, String(value));
    }
  }

  return result;
}

/** Вход, выход и профиль. */
@Service()
export class SessionApi {
  private readonly http = inject(HttpClient);

  me(): Promise<User> {
    return firstValueFrom(this.http.get<User>('/api/session'));
  }

  login(login: string, password: string): Promise<User> {
    return firstValueFrom(this.http.post<User>('/api/session', { login, password }));
  }

  logout(): Promise<unknown> {
    return firstValueFrom(this.http.delete('/api/session'));
  }

  changePassword(currentPassword: string, newPassword: string): Promise<unknown> {
    return firstValueFrom(this.http.put('/api/profile/password', { currentPassword, newPassword }));
  }
}

/** Проекты. */
@Service()
export class WorkspacesApi {
  private readonly http = inject(HttpClient);

  list(filter: WorkspaceFilter): Promise<Paged<Workspace>> {
    return firstValueFrom(this.http.get<Paged<Workspace>>('/api/workspaces', { params: params({ ...filter }) }));
  }

  get(id: string): Promise<Workspace> {
    return firstValueFrom(this.http.get<Workspace>(`/api/workspaces/${id}`));
  }

  create(request: CreateWorkspace): Promise<Workspace> {
    return firstValueFrom(this.http.post<Workspace>('/api/workspaces', request));
  }

  update(id: string, fields: WorkspaceFields): Promise<Workspace> {
    return firstValueFrom(this.http.put<Workspace>(`/api/workspaces/${id}`, fields));
  }

  setStage(id: string, status: ProjectStatus): Promise<Workspace> {
    return firstValueFrom(this.http.put<Workspace>(`/api/workspaces/${id}/stage`, { status }));
  }

  trash(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/workspaces/${id}/trash`, null));
  }

  restore(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/workspaces/${id}/restore`, null));
  }

  purge(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/workspaces/${id}`));
  }
}

/** Версии формата записки. */
@Service()
export class FormatsApi {
  private readonly http = inject(HttpClient);

  list(activeOnly: boolean): Promise<readonly Format[]> {
    return firstValueFrom(this.http.get<Format[]>('/api/formats', { params: params({ active: activeOnly || null }) }));
  }
}
