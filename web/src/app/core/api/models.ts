export type UserRole = 'Admin' | 'User';
export type ProjectType = 'IndustrialObject' | 'NonIndustrialObject' | 'LinearObject';
export type ProjectStatus = 'Draft' | 'Done' | 'Template';
export type WorkspaceScope = 'Available' | 'Mine' | 'Shared' | 'Templates';
export type FileStatus = 'Uploading' | 'Unlinked' | 'Linked';

export interface User {
  readonly id: string;
  readonly login: string;
  readonly lastName: string;
  readonly firstName: string;
  readonly middleName: string | null;
  readonly email: string | null;
  readonly phone: string | null;
  readonly role: UserRole;
  readonly isActive: boolean;
  readonly createdAt: string;
  readonly fullName: string;
}

export interface Paged<T> {
  readonly items: readonly T[];
  readonly total: number;
  readonly page: number;
  readonly pageSize: number;
}

export interface Workspace {
  readonly id: string;
  readonly name: string;
  readonly code: string | null;
  readonly comment: string | null;
  readonly type: ProjectType;
  readonly status: ProjectStatus;
  readonly isPublic: boolean;
  readonly owner: { readonly id: string; readonly name: string };
  readonly format: { readonly id: number; readonly version: string };
  readonly createdAt: string;
  readonly updatedAt: string;
  readonly validatedAt: string | null;
  readonly deletedAt: string | null;
  readonly errorCount: number;
  readonly canEdit: boolean;
  readonly canManage: boolean;
}

export interface WorkspaceFields {
  readonly name: string;
  readonly code: string | null;
  readonly comment: string | null;
  readonly type: ProjectType;
  readonly isPublic: boolean;
}

export interface CreateWorkspace extends WorkspaceFields {
  readonly formatId?: number | null;
  readonly templateId?: string | null;
}

export interface Format {
  readonly id: number;
  readonly version: string;
  readonly major: number;
  readonly minor: number;
  readonly isActive: boolean;
  readonly addedAt: string;
  readonly projectCount: number;
}

export const PROJECT_TYPES: Readonly<Record<ProjectType, string>> = {
  IndustrialObject: 'Производственный объект',
  NonIndustrialObject: 'Непроизводственный объект',
  LinearObject: 'Линейный объект',
};

export const PROJECT_STATUSES: Readonly<Record<ProjectStatus, string>> = {
  Draft: 'В работе',
  Done: 'Завершён',
  Template: 'Шаблон',
};
