import { HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Service, signal } from '@angular/core';
import { FilesApi } from '../../../core/api/api';
import { ProjectFile } from '../../../core/api/models';
import { toProblem } from '../../../core/api/problem';

export type UploadStatus = 'queued' | 'uploading' | 'finishing' | 'done' | 'failed' | 'cancelled';

export interface Upload {
  readonly key: number;
  readonly workspaceId: string;
  readonly name: string;
  readonly folder: string;
  readonly size: number;
  readonly sent: number;
  readonly status: UploadStatus;
  readonly error: string | null;
  /** Байт в секунду за последние секунды загрузки. */
  readonly speed: number;
  readonly fileId: string | null;
  readonly result: ProjectFile | null;
  /** Подписей к файлу и сколько из них уже добавлено. */
  readonly signatures: number;
  readonly signed: number;
  /** Файл уже был в проекте - добавляются только подписи. */
  readonly signOnly: boolean;
}

/** Файл с подписями для загрузки; existing - файл уже в проекте, нужны только подписи. */
export interface UploadRequest {
  readonly blob: File;
  readonly folder: string;
  readonly signatures: readonly File[];
  readonly existing?: ProjectFile | null;
}

interface Job {
  readonly blob: File;
  cancelled: boolean;
  /** Продолжение ранее начатой загрузки. */
  resume: { fileId: string; nextPart: number; partSize: number } | null;
  /** Подписи, которые ещё предстоит добавить после загрузки файла. */
  signatures: File[];
  /** Файл уже в проекте: загружать не нужно. */
  existing: string | null;
}

const PARALLEL = 2;
const RETRIES = 4;

/**
 * Загрузки файлов в фоне: продолжаются при переходах между страницами приложения.
 * Файл передаётся частями строго по порядку; при обрыве связи часть повторяется, а прерванную загрузку
 * можно продолжить с того же места, выбрав тот же файл.
 */
@Service()
export class Uploads {
  private readonly api = inject(FilesApi);
  private readonly jobs = new Map<number, Job>();
  private next = 1;

  readonly items = signal<readonly Upload[]>([]);
  readonly active = computed(() => this.items().filter((item) => item.status === 'queued' || item.status === 'uploading' || item.status === 'finishing'));

  /** Счётчик завершённых загрузок - по нему обновляется список файлов. */
  readonly completed = signal(0);

  forWorkspace(workspaceId: string) {
    return computed(() => this.items().filter((item) => item.workspaceId === workspaceId));
  }

  add(workspaceId: string, files: readonly File[], folder: string): void {
    this.addMany(workspaceId, files.map((blob) => ({ blob, folder, signatures: [] })));
  }

  /** Загрузка папки: файлы вместе с подписями, к уже загруженным файлам - только подписи. */
  addMany(workspaceId: string, requests: readonly UploadRequest[]): void {
    for (const request of requests) {
      this.enqueue(workspaceId, request.blob, request.folder, null, request.existing?.name ?? request.blob.name, request.signatures, request.existing?.id ?? null);
    }
    this.pump();
  }

  /** Продолжить прерванную загрузку: пользователь выбрал тот же файл ещё раз. */
  resume(workspaceId: string, file: ProjectFile, blob: File, partSize: number): string | null {
    if (blob.size !== file.size) {
      return `Выбран другой файл: размер ${blob.size} байт, а загружался файл размером ${file.size} байт`;
    }

    const nextPart = Math.floor(file.received / partSize) + 1;
    this.enqueue(workspaceId, blob, file.folder, { fileId: file.id, nextPart, partSize }, file.name);
    this.pump();
    return null;
  }

  cancel(key: number): void {
    const job = this.jobs.get(key);
    if (job) job.cancelled = true;
    this.update(key, { status: 'cancelled' });
  }

  retry(key: number): void {
    const item = this.items().find((candidate) => candidate.key === key);
    const job = this.jobs.get(key);
    if (!item || !job) return;
    job.cancelled = false;
    this.update(key, { status: 'queued', error: null });
    this.pump();
  }

  dismiss(key: number): void {
    this.jobs.delete(key);
    this.items.update((items) => items.filter((item) => item.key !== key));
  }

  clearFinished(workspaceId: string): void {
    for (const item of this.items()) {
      if (item.workspaceId === workspaceId && (item.status === 'done' || item.status === 'cancelled')) this.dismiss(item.key);
    }
  }

  private enqueue(workspaceId: string, blob: File, folder: string, resume: Job['resume'], name = blob.name, signatures: readonly File[] = [], existing: string | null = null): void {
    const key = this.next++;
    this.jobs.set(key, { blob, cancelled: false, resume, signatures: [...signatures], existing });
    this.items.update((items) => [
      ...items,
      {
        key,
        workspaceId,
        name,
        folder,
        size: existing ? 0 : blob.size,
        sent: 0,
        status: 'queued',
        error: null,
        speed: 0,
        fileId: existing ?? resume?.fileId ?? null,
        result: null,
        signatures: signatures.length,
        signed: 0,
        signOnly: existing !== null,
      },
    ]);
  }

  private pump(): void {
    const running = this.items().filter((item) => item.status === 'uploading' || item.status === 'finishing').length;
    const queued = this.items().filter((item) => item.status === 'queued');

    for (const item of queued.slice(0, Math.max(0, PARALLEL - running))) {
      this.update(item.key, { status: 'uploading' });
      void this.run(item.key).finally(() => this.pump());
    }
  }

  private async run(key: number): Promise<void> {
    const job = this.jobs.get(key);
    const item = this.items().find((candidate) => candidate.key === key);
    if (!job || !item) return;

    try {
      if (job.existing) {
        await this.sign(key, item.workspaceId, job.existing, job);
        return;
      }

      let fileId: string;
      let partSize: number;
      let nextPart: number;

      // Повтор после ошибки продолжает с последней отправленной части (повтор части сервер принимает).
      if (job.resume) {
        ({ fileId, partSize, nextPart } = job.resume);
      } else {
        const state = await this.api.start(item.workspaceId, item.name, item.folder, item.size);
        ({ partSize, nextPart } = state);
        fileId = state.file.id;
      }

      job.resume = { fileId, nextPart, partSize };
      this.update(key, { fileId, sent: Math.min(item.size, (nextPart - 1) * partSize) });

      const total = Math.max(1, Math.ceil(item.size / partSize));
      const started = performance.now();
      const startedAt = (nextPart - 1) * partSize;

      for (let part = nextPart; part <= total; part++) {
        if (job.cancelled) return;

        const chunk = job.blob.slice((part - 1) * partSize, Math.min(item.size, part * partSize));
        await this.withRetries(() => this.api.part(item.workspaceId, fileId, part, chunk));
        job.resume = { fileId, nextPart: part + 1, partSize };

        const sent = Math.min(item.size, part * partSize);
        const seconds = (performance.now() - started) / 1000;
        this.update(key, { sent, speed: seconds > 0 ? (sent - startedAt) / seconds : 0 });
      }

      if (job.cancelled) return;
      this.update(key, { status: 'finishing' });
      const result = await this.withRetries(() => this.api.complete(item.workspaceId, fileId));
      this.update(key, { result, sent: item.size });
      // Файл загружен: при повторе после ошибки в подписях загружать его заново не нужно.
      job.existing = fileId;
      await this.sign(key, item.workspaceId, fileId, job);
    } catch (error) {
      if (job.cancelled) return;
      this.update(key, { status: 'failed', error: error instanceof Error && !(error instanceof HttpErrorResponse) ? error.message : toProblem(error).message });
    }
  }

  /** Добавить подписи к загруженному файлу по одной; добавленные убираются из задания, повтор продолжит с оставшихся. */
  private async sign(key: number, workspaceId: string, fileId: string, job: Job): Promise<void> {
    this.update(key, { status: 'finishing' });
    while (job.signatures.length > 0) {
      if (job.cancelled) return;
      const signature = job.signatures[0];
      await this.withRetries(() => this.api.addSignature(workspaceId, fileId, signature));
      job.signatures.shift();
      this.items.update((items) => items.map((item) => (item.key === key ? { ...item, signed: item.signed + 1 } : item)));
    }
    this.update(key, { status: 'done' });
    this.jobs.delete(key);
    this.completed.update((count) => count + 1);
  }

  /** Обрыв связи и ошибки сервера повторяются с паузой; ошибки в данных - нет. */
  private async withRetries<T>(action: () => Promise<T>): Promise<T> {
    for (let attempt = 1; ; attempt++) {
      try {
        return await action();
      } catch (error) {
        const status = error instanceof HttpErrorResponse ? error.status : 0;
        const transient = status === 0 || status >= 500 || status === 429;
        if (!transient || attempt >= RETRIES) throw error;
        await new Promise((done) => setTimeout(done, 1000 * 2 ** (attempt - 1)));
      }
    }
  }

  private update(key: number, changes: Partial<Upload>): void {
    this.items.update((items) => items.map((item) => (item.key === key ? { ...item, ...changes } : item)));
  }
}
