import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Service } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  CheckReport,
  ContentNode,
  CreateWorkspace,
  Format,
  JournalEntry,
  JournalType,
  Paged,
  ProjectFile,
  ProjectStatus,
  ProjectType,
  SaveContent,
  SchemaElement,
  Signature,
  UploadState,
  User,
  UpgradeBackup,
  UpgradePreview,
  UserRole,
  UserSettings,
  Workspace,
  WorkspaceFields,
  WorkspaceScope,
} from './models';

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

  saveSettings(settings: UserSettings): Promise<User> {
    return firstValueFrom(this.http.put<User>('/api/profile/settings', settings));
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

  /** Новый проект из XML-файла записки; версия формата берётся из файла. */
  import(note: File, fields: WorkspaceFields): Promise<Workspace> {
    const form = new FormData();
    form.append('note', note, note.name);
    form.append('name', fields.name);
    if (fields.code) form.append('code', fields.code);
    if (fields.comment) form.append('comment', fields.comment);
    form.append('type', fields.type);
    form.append('isPublic', String(fields.isPublic));
    return firstValueFrom(this.http.post<Workspace>('/api/workspaces/import', form));
  }

  /** Восстановление из резервной копии: копия загружается частями, затем сервер создаёт проект. */
  startRestore(): Promise<{ readonly id: string; readonly partSize: number }> {
    return firstValueFrom(this.http.post<{ id: string; partSize: number }>('/api/restores', null));
  }

  restorePart(restoreId: string, number: number, content: Blob): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/restores/${restoreId}/parts/${number}`, content, { headers: { 'Content-Type': 'application/octet-stream' } }));
  }

  completeRestore(restoreId: string, parts: number): Promise<Workspace> {
    return firstValueFrom(this.http.post<Workspace>(`/api/restores/${restoreId}/complete`, { parts }));
  }

  cancelRestore(restoreId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/restores/${restoreId}`));
  }

  transfer(id: string, ownerId: string): Promise<Workspace> {
    return firstValueFrom(this.http.put<Workspace>(`/api/workspaces/${id}/owner`, { ownerId }));
  }

  setStage(id: string, status: ProjectStatus): Promise<Workspace> {
    return firstValueFrom(this.http.put<Workspace>(`/api/workspaces/${id}/stage`, { status }));
  }

  trash(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/workspaces/${id}/trash`, null));
  }

  /** Что будет при переводе на другую версию формата (ничего не меняет). */
  upgradePreview(id: string, formatId: number): Promise<UpgradePreview> {
    return firstValueFrom(this.http.get<UpgradePreview>(`/api/workspaces/${id}/upgrade/preview`, { params: { formatId } }));
  }

  upgrade(id: string, formatId: number): Promise<Workspace> {
    return firstValueFrom(this.http.post<Workspace>(`/api/workspaces/${id}/upgrade`, { formatId }));
  }

  upgradeBackup(id: string): Promise<UpgradeBackup> {
    return firstValueFrom(this.http.get<UpgradeBackup>(`/api/workspaces/${id}/upgrade`));
  }

  revertUpgrade(id: string): Promise<Workspace> {
    return firstValueFrom(this.http.post<Workspace>(`/api/workspaces/${id}/upgrade/revert`, null));
  }

  dismissUpgrade(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/workspaces/${id}/upgrade`));
  }

  upgradeNoteUrl(id: string): string {
    return `/api/workspaces/${id}/upgrade/note`;
  }

  restore(id: string): Promise<unknown> {
    return firstValueFrom(this.http.post(`/api/workspaces/${id}/restore`, null));
  }

  purge(id: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/workspaces/${id}`));
  }
}

export interface Person {
  readonly id: string;
  readonly name: string;
  readonly login: string;
}

/** Коллеги для выбора (ФИО и логин) - доступно всем. */
@Service()
export class PeopleApi {
  private readonly http = inject(HttpClient);

  search(search: string): Promise<readonly Person[]> {
    return firstValueFrom(this.http.get<Person[]>('/api/people', { params: params({ search }) }));
  }
}

/** Версии формата записки. */
@Service()
export class FormatsApi {
  private readonly http = inject(HttpClient);

  list(activeOnly: boolean): Promise<readonly Format[]> {
    return firstValueFrom(this.http.get<Format[]>('/api/formats', { params: params({ active: activeOnly || null }) }));
  }

  upload(xsd: File, xsl: File): Promise<Format> {
    const form = new FormData();
    form.append('xsd', xsd, xsd.name);
    form.append('xsl', xsl, xsl.name);
    return firstValueFrom(this.http.post<Format>('/api/formats', form));
  }

  setActive(id: number, isActive: boolean): Promise<Format> {
    return firstValueFrom(this.http.put<Format>(`/api/formats/${id}/active`, { isActive }));
  }

  remove(id: number): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/formats/${id}`));
  }

  fileUrl(id: number, kind: 'xsd' | 'xsl'): string {
    return `/api/formats/${id}/files/${kind}`;
  }
}

export interface MemberFields {
  readonly lastName: string;
  readonly firstName: string;
  readonly middleName: string | null;
  readonly email: string | null;
  readonly phone: string | null;
  readonly role: UserRole;
}

/** Участники (только для администратора). */
@Service()
export class MembersApi {
  private readonly http = inject(HttpClient);

  list(search: string, active: boolean | null, page: number, pageSize: number): Promise<Paged<User>> {
    return firstValueFrom(this.http.get<Paged<User>>('/api/members', { params: params({ search, active, page, pageSize }) }));
  }

  get(id: string): Promise<User> {
    return firstValueFrom(this.http.get<User>(`/api/members/${id}`));
  }

  create(login: string, password: string, fields: MemberFields): Promise<User> {
    return firstValueFrom(this.http.post<User>('/api/members', { login, password, ...fields }));
  }

  update(id: string, fields: MemberFields): Promise<User> {
    return firstValueFrom(this.http.put<User>(`/api/members/${id}`, fields));
  }

  setActive(id: string, isActive: boolean): Promise<User> {
    return firstValueFrom(this.http.put<User>(`/api/members/${id}/active`, { isActive }));
  }

  resetPassword(id: string, newPassword: string): Promise<unknown> {
    return firstValueFrom(this.http.put(`/api/members/${id}/password`, { newPassword }));
  }
}

export interface JournalFilter {
  readonly search?: string;
  readonly userId?: string | null;
  readonly types?: readonly JournalType[];
  readonly from?: Date | null;
  readonly to?: Date | null;
}

/** Журнал действий (только для администратора). */
@Service()
export class JournalApi {
  private readonly http = inject(HttpClient);

  list(filter: JournalFilter, page: number, pageSize: number): Promise<Paged<JournalEntry>> {
    return firstValueFrom(this.http.get<Paged<JournalEntry>>('/api/journal', { params: journalParams(filter).set('page', page).set('pageSize', pageSize) }));
  }

  exportUrl(filter: JournalFilter): string {
    return `/api/journal/export?${journalParams(filter).set('offset', new Date().getTimezoneOffset()).toString()}`;
  }
}

function journalParams(filter: JournalFilter): HttpParams {
  let result = params({ search: filter.search, userId: filter.userId, from: filter.from?.toISOString(), to: filter.to?.toISOString() });
  for (const type of filter.types ?? []) result = result.append('type', type);
  return result;
}

/** Записка: чтение и сохранение разделов. */
@Service()
export class NoteApi {
  private readonly http = inject(HttpClient);

  section(workspaceId: string, path: string | null): Promise<ContentNode> {
    return firstValueFrom(this.http.get<ContentNode>(`/api/workspaces/${workspaceId}/content`, { params: params({ path }) }));
  }

  save(workspaceId: string, path: string, changes: SaveContent): Promise<ContentNode> {
    return firstValueFrom(this.http.put<ContentNode>(`/api/workspaces/${workspaceId}/content`, changes, { params: params({ path }) }));
  }

  attachFile(workspaceId: string, path: string, fingerprint: string, fileId: string): Promise<ContentNode> {
    return firstValueFrom(this.http.put<ContentNode>(`/api/workspaces/${workspaceId}/content/file`, { fingerprint, fileId }, { params: params({ path }) }));
  }

  xmlUrl(workspaceId: string): string {
    return `/api/workspaces/${workspaceId}/content/xml`;
  }

  previewUrl(workspaceId: string): string {
    return `/api/workspaces/${workspaceId}/preview`;
  }

  packageUrl(workspaceId: string, all = false): string {
    return `/api/workspaces/${workspaceId}/package${all ? '?all=true' : ''}`;
  }

  /** Резервная копия проекта (.itpz) - для переноса на другой сервер. */
  backupUrl(workspaceId: string): string {
    return `/api/workspaces/${workspaceId}/backup`;
  }
}

/** Описание формата из схемы. Ответы не меняются, поэтому кэшируются на всё время работы. */
@Service()
export class SchemaApi {
  private readonly http = inject(HttpClient);
  private readonly cache = new Map<string, Promise<SchemaElement>>();

  /** path - адрес раздела записки (индексы допускаются: /A[1]/B[2]). */
  element(formatId: number, path: string | null): Promise<SchemaElement> {
    const key = `${formatId}:${schemaPath(path)}`;
    let pending = this.cache.get(key);

    if (!pending) {
      pending = firstValueFrom(this.http.get<SchemaElement>(`/api/formats/${formatId}/tree`, { params: params({ path: schemaPath(path) }) }));
      pending.catch(() => this.cache.delete(key));
      this.cache.set(key, pending);
    }

    return pending;
  }
}

/** Адрес в схеме: без индексов и ведущей косой черты. */
export function schemaPath(path: string | null): string {
  return (path ?? '').replace(/\[\d+\]/g, '').replace(/^\/+/, '');
}

/** Проверка записки. */
@Service()
export class ChecksApi {
  private readonly http = inject(HttpClient);

  last(workspaceId: string): Promise<CheckReport> {
    return firstValueFrom(this.http.get<CheckReport>(`/api/workspaces/${workspaceId}/checks`));
  }

  run(workspaceId: string): Promise<CheckReport> {
    return firstValueFrom(this.http.post<CheckReport>(`/api/workspaces/${workspaceId}/checks`, null));
  }
}

/** Файлы проекта. */
@Service()
export class FilesApi {
  private readonly http = inject(HttpClient);

  list(workspaceId: string): Promise<readonly ProjectFile[]> {
    return firstValueFrom(this.http.get<ProjectFile[]>(`/api/workspaces/${workspaceId}/files`));
  }

  start(workspaceId: string, name: string, folder: string, size: number): Promise<UploadState> {
    return firstValueFrom(this.http.post<UploadState>(`/api/workspaces/${workspaceId}/files`, { name, folder, size }));
  }

  part(workspaceId: string, fileId: string, number: number, content: Blob): Promise<unknown> {
    return firstValueFrom(
      this.http.put(`/api/workspaces/${workspaceId}/files/${fileId}/parts/${number}`, content, { headers: { 'Content-Type': 'application/octet-stream' } }),
    );
  }

  complete(workspaceId: string, fileId: string): Promise<ProjectFile> {
    return firstValueFrom(this.http.post<ProjectFile>(`/api/workspaces/${workspaceId}/files/${fileId}/complete`, null));
  }

  remove(workspaceId: string, fileId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/workspaces/${workspaceId}/files/${fileId}`));
  }

  addSignature(workspaceId: string, fileId: string, signature: File): Promise<Signature> {
    const form = new FormData();
    form.append('signature', signature, signature.name);
    return firstValueFrom(this.http.post<Signature>(`/api/workspaces/${workspaceId}/files/${fileId}/signatures`, form));
  }

  removeSignature(workspaceId: string, fileId: string, signatureId: string): Promise<unknown> {
    return firstValueFrom(this.http.delete(`/api/workspaces/${workspaceId}/files/${fileId}/signatures/${signatureId}`));
  }

  downloadUrl(workspaceId: string, fileId: string): string {
    return `/api/workspaces/${workspaceId}/files/${fileId}/content`;
  }

  signatureUrl(workspaceId: string, fileId: string, signatureId: string): string {
    return `/api/workspaces/${workspaceId}/files/${fileId}/signatures/${signatureId}`;
  }
}
