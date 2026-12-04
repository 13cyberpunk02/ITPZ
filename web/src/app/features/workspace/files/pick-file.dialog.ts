import { Component, computed, effect, inject, resource, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TuiButton, TuiDialogContext, TuiIcon, TuiInput, TuiLoader } from '@taiga-ui/core';
import { TuiChip, TuiProgressBar } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { FilesApi } from '../../../core/api/api';
import { ProjectFile } from '../../../core/api/models';
import { FileSizePipe } from '../../../shared/text';
import { Uploads } from './uploads';

export interface PickFileData {
  readonly workspaceId: string;
  /** Уже выбранный файл (подсвечивается). */
  readonly current: { readonly name: string; readonly folder: string } | null;
  /** Допустимые форматы (для моделей), иначе - любые. */
  readonly formats: readonly string[];
}

/** Выбор файла для раздела записки; новый файл можно загрузить здесь же. */
@Component({
  selector: 'app-pick-file-dialog',
  imports: [FileSizePipe, FormsModule, TuiButton, TuiChip, TuiIcon, TuiInput, TuiLoader, TuiProgressBar],
  template: `
    <div class="head">
      <tui-textfield class="search" iconStart="@tui.search" [tuiTextfieldCleaner]="true">
        <input tuiInput placeholder="Поиск" aria-label="Поиск файла" [(ngModel)]="search" autocomplete="off" />
      </tui-textfield>
      <label tuiButton appearance="secondary" size="m" iconStart="@tui.upload" class="upload">
        Загрузить новый
        <input type="file" class="visually-hidden" (change)="upload($any($event.target))" />
      </label>
    </div>

    @if (formats().length > 0) {
      <p class="formats">Подходят файлы форматов: {{ formats().join(', ') }}</p>
    }

    @for (item of pending(); track item.key) {
      <div class="pending">
        <span>{{ item.name }}</span>
        @if (item.status === 'failed') {
          <span class="pending__error">{{ item.error }}</span>
        } @else {
          <progress tuiProgressBar size="xs" max="100" [value]="item.size ? (item.sent / item.size) * 100 : 100"></progress>
        }
      </div>
    }

    <tui-loader [loading]="files.isLoading()" class="list-wrap">
      <ul class="list" role="listbox" aria-label="Файлы проекта">
        @for (file of visible(); track file.id) {
          <li>
            <button
              type="button"
              role="option"
              class="item"
              [class.item_current]="isCurrent(file)"
              [attr.aria-selected]="isCurrent(file)"
              [disabled]="!fits(file)"
              (click)="context.completeWith(file)"
            >
              <tui-icon icon="@tui.file" class="item__icon" />
              <span class="item__text">
                <span class="item__name">{{ file.folder ? file.folder + '/' : '' }}{{ file.name }}</span>
                <span class="item__meta">
                  {{ file.size | fileSize }} · CRC32 {{ file.checksum }}
                  @if (file.signatures.length > 0) {
                    · {{ file.signatures.length }} подп.
                  }
                </span>
              </span>
              @if (isCurrent(file)) {
                <span tuiChip size="xxs" appearance="positive">Выбран</span>
              } @else if (file.status === 'Linked') {
                <span tuiChip size="xxs" appearance="neutral">Уже в записке</span>
              }
            </button>
          </li>
        } @empty {
          <li class="empty">
            @if (search()) {
              Ничего не найдено
            } @else {
              В проекте пока нет загруженных файлов - загрузите новый.
            }
          </li>
        }
      </ul>
    </tui-loader>
  `,
  styles: `
    .head { display: flex; gap: 0.75rem; flex-wrap: wrap; }
    .search { flex: 1 1 14rem; }
    .upload { cursor: pointer; }
    .formats { margin: 0.75rem 0 0; color: var(--tui-text-secondary); font: var(--tui-typography-body-s); }
    .pending { display: grid; gap: 0.375rem; margin-top: 0.75rem; font: var(--tui-typography-body-s); }
    .pending__error { color: var(--tui-text-negative); }
    .list-wrap { display: block; margin-top: 0.75rem; }
    .list { display: grid; gap: 0.25rem; max-height: 22rem; overflow: auto; margin: 0; padding: 0; list-style: none; }
    .item {
      display: flex; align-items: center; gap: 0.75rem; width: 100%; padding: 0.625rem 0.75rem;
      border: none; border-radius: var(--tui-radius-m); background: none; color: inherit; font: inherit; text-align: left; cursor: pointer;
    }
    .item:hover:not(:disabled), .item_current { background: var(--tui-background-neutral-1); }
    .item:disabled { opacity: 0.45; cursor: default; }
    .item__icon { flex-shrink: 0; color: var(--tui-text-secondary); }
    .item__text { display: grid; flex: 1; min-width: 0; }
    .item__name { overflow: hidden; font-weight: 500; text-overflow: ellipsis; white-space: nowrap; }
    .item__meta { color: var(--tui-text-secondary); font: var(--tui-typography-body-s); }
    .empty { padding: 1.5rem; color: var(--tui-text-secondary); text-align: center; }
  `,
})
export class PickFileDialog {
  private readonly api = inject(FilesApi);
  private readonly uploads = inject(Uploads);

  protected readonly context = injectContext<TuiDialogContext<ProjectFile | undefined, PickFileData>>();
  protected readonly search = signal('');
  protected readonly formats = signal(this.context.data.formats.map((format) => format.toLowerCase()));

  private readonly started = signal<readonly number[]>([]);

  protected readonly files = resource({
    params: () => ({ done: this.uploads.completed() }),
    loader: () => this.api.list(this.context.data.workspaceId),
  });

  protected readonly visible = computed(() => {
    const query = this.search().trim().toLowerCase();
    return (this.files.value() ?? [])
      .filter((file) => file.status !== 'Uploading' && (!query || `${file.folder}/${file.name}`.toLowerCase().includes(query)))
      .sort((a, b) => Number(this.fits(b)) - Number(this.fits(a)) || a.name.localeCompare(b.name, 'ru'));
  });

  protected readonly pending = computed(() => this.uploads.items().filter((item) => this.started().includes(item.key) && item.status !== 'done'));

  constructor() {
    // Только что загруженный здесь файл выбирается сразу.
    effect(() => {
      const done = this.uploads.items().find((item) => this.started().includes(item.key) && item.status === 'done' && item.result);
      if (done?.result) untracked(() => this.context.completeWith(done.result!));
    });
  }

  protected upload(input: HTMLInputElement): void {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    const before = new Set(this.uploads.items().map((item) => item.key));
    this.uploads.add(this.context.data.workspaceId, [file], this.context.data.current?.folder ?? '');
    const added = this.uploads.items().filter((item) => !before.has(item.key)).map((item) => item.key);
    this.started.update((keys) => [...keys, ...added]);
  }

  protected fits(file: ProjectFile): boolean {
    const formats = this.formats();
    return formats.length === 0 || formats.includes(file.extension.toLowerCase());
  }

  protected isCurrent(file: ProjectFile): boolean {
    const current = this.context.data.current;
    return !!current && current.name === file.name && current.folder === file.folder;
  }
}
