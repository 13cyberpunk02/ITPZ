import { Component, DestroyRef, inject, signal } from '@angular/core';
import { TuiButton, TuiDialogContext, TuiIcon } from '@taiga-ui/core';
import { TuiProgressBar } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { WorkspacesApi } from '../../core/api/api';
import { Workspace } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';
import { FileSizePipe } from '../../shared/text';

/** Что видно из начала файла копии: опись идёт первой. */
interface BackupInfo {
  readonly name: string | null;
  readonly schema: string | null;
  readonly problem: string | null;
}

/** Опись копии - в первых килобайтах файла; читаем немного, чтобы сразу показать, что за проект. */
async function inspectBackup(file: File): Promise<BackupInfo> {
  const head = await file.slice(0, 256 * 1024).text();
  if (!head.includes('"format": "itpz-project"')) {
    return { name: null, schema: null, problem: 'Это не резервная копия проекта ITPZ' };
  }
  const project = head.slice(head.indexOf('"project"'));
  const field = (key: string): string | null => {
    const match = new RegExp(`"${key}": "((?:[^"\\\\]|\\\\.)*)"`).exec(project);
    return match ? (JSON.parse(`"${match[1]}"`) as string) : null;
  };
  return { name: field('name'), schema: field('schema'), problem: null };
}

const RETRIES = 3;

/** Восстановление проекта из резервной копии (.itpz), скачанной на этом или другом сервере. */
@Component({
  selector: 'app-restore-project-dialog',
  imports: [FileSizePipe, TuiButton, TuiIcon, TuiProgressBar],
  template: `
    <div class="body">
      <label
        class="drop"
        [class.drop_over]="dragging()"
        [class.drop_filled]="file() && !info()?.problem"
        [class.drop_bad]="!!info()?.problem"
        [class.drop_busy]="stage() !== 'idle'"
        (dragover)="$event.preventDefault(); dragging.set(true)"
        (dragleave)="dragging.set(false)"
        (drop)="drop($event)"
      >
        <tui-icon [icon]="file() && !info()?.problem ? '@tui.file-check' : '@tui.archive-restore'" class="drop__icon" />
        <span class="drop__text">
          @if (file(); as picked) {
            <strong>{{ picked.name }}</strong>
            <span>{{ picked.size | fileSize }}</span>
            @if (info(); as about) {
              @if (about.problem) {
                <span class="drop__bad">{{ about.problem }}</span>
              } @else {
                <span>Проект «{{ about.name }}»@if (about.schema) { · формат записки {{ about.schema }} }</span>
              }
            }
          } @else {
            <strong>Выберите файл резервной копии .itpz</strong>
            <span class="drop__hint">или перетащите его сюда. Копию скачивают в проекте: «Скачать» → «Резервная копия проекта».</span>
          }
        </span>
        <input type="file" accept=".itpz" class="visually-hidden" [disabled]="stage() !== 'idle'" (change)="pick($any($event.target).files[0]); $any($event.target).value = ''" />
      </label>

      <p class="note">
        Будет создан новый проект с той же запиской, всеми файлами, папками и подписями. Владельцем станете вы. Проекты на этом сервере не меняются.
      </p>

      @if (stage() === 'upload') {
        <div class="progress" role="status">
          <span>Загружаю копию… {{ percent() }}%</span>
          <progress tuiProgressBar size="s" [value]="sent()" [max]="file()?.size || 1"></progress>
        </div>
      } @else if (stage() === 'restore') {
        <div class="progress" role="status">
          <span>Раскладываю файлы и создаю проект… Для большой копии это может занять несколько минут.</span>
          <progress tuiProgressBar size="s"></progress>
        </div>
      }

      @if (error(); as message) {
        <p class="error" role="alert">{{ message }}</p>
      }

      <div class="actions">
        <button tuiButton type="button" appearance="secondary" (click)="cancel()">Отмена</button>
        <button tuiButton type="button" iconStart="@tui.archive-restore" [disabled]="!file() || !!info()?.problem || stage() !== 'idle'" (click)="restore()">
          Восстановить
        </button>
      </div>
    </div>
  `,
  styles: `
    .body {
      display: grid;
      gap: 1rem;
    }

    .drop {
      display: flex;
      align-items: center;
      gap: 1rem;
      padding: 1rem 1.25rem;
      border: 2px dashed var(--tui-border-normal);
      border-radius: var(--tui-radius-m);
      cursor: pointer;
      transition:
        border-color 0.15s,
        background 0.15s;

      &:hover,
      &_over {
        border-color: var(--tui-background-accent-1);
        background: var(--tui-background-neutral-1);
      }

      &:focus-within {
        outline: 2px solid var(--tui-border-focus);
      }

      &_filled {
        border-style: solid;
        border-color: var(--tui-status-positive);
      }

      &_bad {
        border-color: var(--tui-status-negative);
      }

      &_busy {
        pointer-events: none;
        opacity: 0.7;
      }
    }

    .drop__icon {
      flex-shrink: 0;
      width: 2rem;
      height: 2rem;
      color: var(--tui-text-secondary);
    }

    .drop__text {
      display: grid;
      gap: 0.125rem;
      min-width: 0;

      strong {
        overflow-wrap: anywhere;
      }
    }

    .drop__hint,
    .note {
      margin: 0;
      color: var(--tui-text-secondary);
      font: var(--tui-typography-body-s);
    }

    .drop__bad,
    .error {
      margin: 0;
      color: var(--tui-text-negative);
    }

    .progress {
      display: grid;
      gap: 0.5rem;
      font: var(--tui-typography-body-s);
      color: var(--tui-text-secondary);
    }

    .actions {
      display: flex;
      justify-content: flex-end;
      gap: 0.75rem;
    }
  `,
})
export class RestoreProjectDialog {
  private readonly api = inject(WorkspacesApi);
  protected readonly context = injectContext<TuiDialogContext<Workspace | undefined, void>>();

  protected readonly file = signal<File | null>(null);
  protected readonly info = signal<BackupInfo | null>(null);
  protected readonly dragging = signal(false);
  protected readonly stage = signal<'idle' | 'upload' | 'restore'>('idle');
  protected readonly sent = signal(0);
  protected readonly error = signal<string | null>(null);

  private restoreId: string | null = null;
  private cancelled = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.cancelled = true;
    });
  }

  protected percent(): number {
    const size = this.file()?.size ?? 0;
    return size > 0 ? Math.floor((this.sent() / size) * 100) : 0;
  }

  protected async pick(file: File | null | undefined): Promise<void> {
    this.dragging.set(false);
    this.error.set(null);
    if (!file) return;
    this.file.set(file);
    this.info.set(null);
    this.info.set(file.name.toLowerCase().endsWith('.itpz') ? await inspectBackup(file) : { name: null, schema: null, problem: 'Нужен файл резервной копии .itpz' });
  }

  protected drop(event: DragEvent): void {
    event.preventDefault();
    void this.pick(event.dataTransfer?.files[0]);
  }

  protected async restore(): Promise<void> {
    const file = this.file();
    if (!file) return;
    this.error.set(null);
    this.sent.set(0);
    this.stage.set('upload');

    try {
      const { id, partSize } = await this.api.startRestore();
      this.restoreId = id;
      const parts = Math.max(1, Math.ceil(file.size / partSize));

      for (let number = 1; number <= parts; number++) {
        if (this.cancelled) return;
        const blob = file.slice((number - 1) * partSize, number * partSize);
        await this.withRetries(() => this.api.restorePart(id, number, blob));
        this.sent.set(Math.min(file.size, number * partSize));
      }

      this.stage.set('restore');
      const created = await this.api.completeRestore(id, parts);
      this.restoreId = null;
      this.context.completeWith(created);
    } catch (error) {
      const problem = toProblem(error);
      this.error.set(problem.fields['archive']?.[0] ?? problem.message);
      this.stage.set('idle');
      this.discard();
    }
  }

  protected cancel(): void {
    this.cancelled = true;
    this.discard();
    this.context.completeWith(undefined);
  }

  /** Загруженные части больше не нужны; если не удалось - их уберёт фоновая очистка. */
  private discard(): void {
    if (this.restoreId) {
      void this.api.cancelRestore(this.restoreId).catch(() => undefined);
      this.restoreId = null;
    }
  }

  private async withRetries<T>(action: () => Promise<T>): Promise<T> {
    for (let attempt = 1; ; attempt++) {
      try {
        return await action();
      } catch (error) {
        if (attempt >= RETRIES || toProblem(error).status === 400) throw error;
        await new Promise((resolve) => setTimeout(resolve, 1000 * attempt));
      }
    }
  }
}
