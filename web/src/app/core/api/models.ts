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
  readonly settings: UserSettings;
}

/** Как пользователь работает с запиской: одной страницей, пошагово или по разделам. */
export type NoteView = 'Document' | 'Steps' | 'Sections';

export interface UserSettings {
  readonly noteView: NoteView;
  readonly autoSave: boolean;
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
  /** Версия формата до последнего перевода, пока его можно отменить. */
  readonly upgradedFrom: WorkspaceFormat | null;
}

export interface WorkspaceFormat {
  readonly id: number;
  readonly version: string;
}

/** Значение, которому нет места в новой версии формата. */
export interface LostValue {
  readonly path: string;
  readonly where: string;
  readonly label: string;
  readonly value: string;
}

export interface UpgradePreview {
  readonly from: WorkspaceFormat;
  readonly to: WorkspaceFormat;
  readonly moved: number;
  readonly lost: readonly LostValue[];
  readonly renamed: readonly string[];
  readonly errorsBefore: number;
  readonly errorsAfter: number;
}

export interface UpgradeBackup {
  readonly from: WorkspaceFormat;
  readonly createdAt: string;
  readonly moved: number;
  readonly lost: readonly LostValue[];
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

/* Записка */

export interface ContentItem {
  readonly name: string;
  readonly path: string;
  readonly isSection: boolean;
  readonly value: string | null;
  readonly title: string | null;
  readonly problemCount: number;
  /** В разделе есть заполненные значения (в нём или во вложенных разделах). */
  readonly filled: boolean;
}

export interface SectionProblem {
  readonly path: string;
  readonly message: string;
}

export interface ContentNode {
  readonly path: string;
  readonly name: string;
  readonly fingerprint: string;
  readonly attributes: Readonly<Record<string, string>>;
  readonly text: string | null;
  readonly items: readonly ContentItem[];
  readonly problems: readonly SectionProblem[];
  readonly canEdit: boolean;
  /** Названия разделов по пути от корня (без корня) до этого раздела. */
  readonly trail: readonly (string | null)[];
}

export interface ContentItemInput {
  readonly name: string;
  readonly value?: string | null;
  readonly keep?: string | null;
}

export interface SaveContent {
  readonly fingerprint: string;
  readonly attributes?: Readonly<Record<string, string | null>>;
  readonly text?: string | null;
  readonly items?: readonly ContentItemInput[];
}

/* Схема */

export interface EnumerationValue {
  readonly value: string;
  readonly annotation: string | null;
}

export interface SimpleType {
  readonly name: string | null;
  readonly baseType: string;
  readonly annotation: string | null;
  readonly patterns: readonly string[];
  readonly length: number | null;
  readonly minLength: number | null;
  readonly maxLength: number | null;
  readonly minInclusive: string | null;
  readonly maxInclusive: string | null;
  readonly enumeration: readonly EnumerationValue[];
}

export interface AttributeDef {
  readonly name: string;
  readonly annotation: string | null;
  readonly isRequired: boolean;
  readonly fixedValue: string | null;
  readonly type: SimpleType;
}

export interface ChildElement {
  readonly path: string;
  readonly name: string;
  readonly label: string;
  readonly annotation: string | null;
  readonly minOccurs: number;
  readonly maxOccurs: number | null;
  readonly fixedValue: string | null;
  readonly isComplex: boolean;
  readonly typeName: string | null;
  readonly value: SimpleType | null;
}

export type Particle =
  | { readonly kind: 'element'; readonly element: ChildElement }
  | { readonly kind: 'sequence'; readonly minOccurs: number; readonly maxOccurs: number | null; readonly items: readonly Particle[] }
  | { readonly kind: 'choice'; readonly minOccurs: number; readonly maxOccurs: number | null; readonly items: readonly Particle[] };

export interface SchemaElement {
  readonly path: string;
  readonly name: string;
  readonly label: string;
  readonly annotation: string | null;
  readonly minOccurs: number;
  readonly maxOccurs: number | null;
  readonly fixedValue: string | null;
  readonly value: SimpleType | null;
  readonly complex: {
    readonly name: string | null;
    readonly annotation: string | null;
    readonly attributes: readonly AttributeDef[];
    readonly text: SimpleType | null;
    readonly content: Particle | null;
  } | null;
}

/* Проверка */

export interface CheckProblem {
  readonly path: string;
  readonly section: string;
  readonly sectionLabel: string;
  readonly message: string;
}

export interface CheckReport {
  readonly checkedAt: string | null;
  readonly isValid: boolean;
  readonly total: number;
  readonly problems: readonly CheckProblem[];
}

/* Файлы */

export interface Signature {
  readonly id: string;
  readonly name: string;
  readonly size: number;
  readonly checksum: string;
}

export interface ProjectFile {
  readonly id: string;
  readonly name: string;
  readonly folder: string;
  readonly extension: string;
  readonly size: number;
  readonly checksum: string | null;
  readonly status: FileStatus;
  readonly createdAt: string;
  readonly received: number;
  readonly signatures: readonly Signature[];
}

export interface UploadState {
  readonly file: ProjectFile;
  readonly partSize: number;
  readonly nextPart: number;
  readonly totalParts: number;
}

export type JournalType =
  | 'Login'
  | 'Logout'
  | 'LoginFailed'
  | 'UserCreated'
  | 'UserChanged'
  | 'UserStatusChanged'
  | 'ProjectCreated'
  | 'ProjectChanged'
  | 'ProjectDeleted'
  | 'NoteChanged'
  | 'CheckRun'
  | 'FileUploaded'
  | 'FileChanged'
  | 'FileDeleted'
  | 'Downloaded'
  | 'FormatChanged';

export interface JournalEntry {
  readonly id: number;
  readonly occurredAt: string;
  readonly type: JournalType;
  readonly userId: string | null;
  readonly userName: string;
  readonly title: string;
  readonly entity: string | null;
  readonly details: string | null;
}
