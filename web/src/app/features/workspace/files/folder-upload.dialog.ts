import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { TuiButton, TuiCheckbox, TuiDialogContext, TuiIcon } from '@taiga-ui/core';
import { TuiChip, TuiProgressBar } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { FileSizePipe, PluralPipe } from '../../../shared/text';
import { FolderPlan, PlanItem, PlanSignature } from './folder-plan';
import { SignatureInfo } from './signature';
import { MatchProgress, matchByContent } from './signature-match';
import { UploadRequest } from './uploads';

export interface FolderUploadData {
  readonly plan: FolderPlan;
}

interface Row {
  readonly item: PlanItem;
  /** Подписи, которые будут добавлены: свои и вручную назначенные, без уже имеющихся у файла. */
  readonly signatures: readonly PlanSignature[];
  /** Делать нечего: файл уже в проекте и все его подписи на месте. */
  readonly done: boolean;
}

interface Group {
  readonly folder: string;
  readonly rows: readonly Row[];
}

/** Предпросмотр загрузки папки: какие файлы загрузятся и с какими подписями; лишнее можно снять. */
@Component({
  selector: 'app-folder-upload-dialog',
  imports: [FileSizePipe, PluralPipe, TuiButton, TuiCheckbox, TuiChip, TuiIcon, TuiProgressBar],
  template: `
    <p class="lead">
      Папка «{{ plan.root }}»: {{ plan.items.length | plural: 'файл' : 'файла' : 'файлов' }}, {{ totalSignatures() | plural: 'подпись' : 'подписи' : 'подписей' }}.
      @if (existingCount() > 0) {
        Уже в проекте: {{ existingCount() }} - заново не загружаются, к ним добавятся только недостающие подписи.
      }
    </p>

    <div class="list" role="list" aria-label="Файлы папки">
      @for (group of groups(); track group.folder) {
        <div class="folder" role="listitem">
          <tui-icon icon="@tui.folder" />
          {{ group.folder || 'Корень архива' }}
        </div>
        @for (row of group.rows; track row.item.key) {
          <label class="row" role="listitem" [class.row_off]="!isOn(row)" [class.row_done]="row.done">
            <input tuiCheckbox type="checkbox" size="s" [checked]="isOn(row)" [disabled]="row.done" (change)="toggle(row.item.key)" [attr.aria-label]="'Загрузить ' + row.item.name" />
            <span class="row__main">
              <span class="row__name">{{ row.item.name }}</span>
              <span class="row__meta">
                @if (row.item.existing) {
                  <span tuiChip size="xxs" appearance="neutral">{{ row.done ? 'Уже в проекте, подписи на месте' : 'Уже в проекте' }}</span>
                } @else {
                  {{ row.item.blob.size | fileSize }}
                }
                @for (signature of row.signatures; track signature.path) {
                  <span tuiChip size="xxs" appearance="positive" class="sig" [title]="byContent().has(signature.path) ? signature.path + ' - найдена по содержимому файла' : signature.path"><tui-icon [icon]="byContent().has(signature.path) ? '@tui.fingerprint' : '@tui.pen-line'" /> {{ signature.name }}</span>
                }
                @for (name of row.item.present; track name) {
                  <span tuiChip size="xxs" appearance="neutral" class="sig" title="Эта подпись у файла уже есть"><tui-icon icon="@tui.check" /> {{ name }}</span>
                }
                @if (!row.item.existing && row.signatures.length === 0) {
                  <span tuiChip size="xxs" appearance="warning">без подписи</span>
                }
              </span>
            </span>
          </label>
        }
      }
    </div>

    @if (plan.orphans.length > 0) {
      <section class="orphans" aria-label="Подписи без файла">
        <h3>Подписи без файла · {{ plan.orphans.length }}</h3>
        <p class="hint">
          По имени файл не найден или подходит несколько. Программа читает подпись - в ней записан хэш подписанного файла - и ищет файл с таким
          содержимым. Найденный файл подставляется сам, его можно поменять или оставить «Не загружать».
        </p>
        @if (checking(); as progress) {
          <div class="checking" role="status">
            <span>Сверяю подписи с содержимым файлов… {{ percent(progress) }}%</span>
            <progress tuiProgressBar size="xs" [value]="progress.done" [max]="progress.total || 1"></progress>
          </div>
        }
        @for (orphan of plan.orphans; track orphan.path) {
          <div class="orphan">
            <span class="orphan__text">
              <span class="orphan__name" [title]="orphan.path"><tui-icon icon="@tui.pen-line" /> {{ orphan.path }}</span>
              @if (orphan.candidates.length > 1 && !byContent().has(orphan.path)) {
                <span class="orphan__hint">подходит несколько: {{ orphan.candidates.join(', ') }}</span>
              }
              @if (signers(orphan.path); as signers) {
                <span class="orphan__hint">Подписал: {{ signers }}</span>
              }
              @if (byContent().get(orphan.path); as key) {
                <span class="orphan__found"><tui-icon icon="@tui.fingerprint" /> Найден по содержимому: {{ key }}</span>
              } @else if (checked()) {
                <span class="orphan__hint">{{ infos().get(orphan.path) ? 'Файла с таким содержимым в выбранной папке нет' : 'Не удалось прочитать подпись - это не подпись CMS' }}</span>
              }
            </span>
            <select class="orphan__select" [value]="assigned().get(orphan.path) ?? ''" (change)="assign(orphan.path, $any($event.target).value)" [attr.aria-label]="'Файл для подписи ' + orphan.name">
              <option value="">Не загружать</option>
              @for (key of options(orphan.candidates); track key) {
                <option [value]="key">{{ key }}</option>
              }
            </select>
          </div>
        }
      </section>
    }

    @if (plan.skipped.length > 0) {
      <details class="skipped">
        <summary>Пропущено · {{ plan.skipped.length }}</summary>
        <ul>
          @for (skip of plan.skipped; track skip.path) {
            <li>{{ skip.path }} - {{ skip.reason }}</li>
          }
        </ul>
      </details>
    }

    <div class="actions">
      <button tuiButton type="button" appearance="secondary" size="m" (click)="context.completeWith(null)">Отмена</button>
      <button tuiButton type="button" size="m" iconStart="@tui.upload" [disabled]="summary().files + summary().signatures === 0" (click)="submit()">
        @if (summary().files > 0) {
          Загрузить {{ summary().files | plural: 'файл' : 'файла' : 'файлов' }}{{ summary().signatures > 0 ? ' и ' : '' }}
        } @else if (summary().signatures > 0) {
          Добавить
        }
        @if (summary().signatures > 0) {
          {{ summary().signatures | plural: 'подпись' : 'подписи' : 'подписей' }}
        }
        @if (summary().files + summary().signatures === 0) {
          Нечего загружать
        }
      </button>
    </div>
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }

    .lead {
      margin: 0;
      color: var(--tui-text-secondary);
    }

    .list {
      max-block-size: 50vh;
      overflow: auto;
      border: 1px solid var(--tui-border-normal);
      border-radius: var(--tui-radius-m);
    }

    .folder {
      position: sticky;
      inset-block-start: 0;
      z-index: 1;
      display: flex;
      align-items: center;
      gap: 0.5rem;
      padding: 0.5rem 0.75rem;
      background: var(--tui-background-neutral-1-hover);
      font: var(--tui-typography-body-s);
      font-weight: 600;
    }

    .folder tui-icon {
      font-size: 1rem;
    }

    .row {
      display: flex;
      align-items: flex-start;
      gap: 0.75rem;
      padding: 0.5rem 0.75rem;
      border-block-start: 1px solid var(--tui-border-normal);
      cursor: pointer;
    }

    .row_off .row__main {
      opacity: 0.45;
    }

    .row_done {
      cursor: default;
    }

    .row__main {
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
      min-inline-size: 0;
    }

    .row__name {
      overflow-wrap: anywhere;
    }

    .row__meta {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 0.25rem 0.375rem;
      font: var(--tui-typography-body-s);
      color: var(--tui-text-secondary);
    }

    .sig tui-icon {
      font-size: 0.75rem;
    }

    .orphans h3 {
      margin: 0 0 0.25rem;
      font: var(--tui-typography-heading-h6);
    }

    .hint {
      margin: 0 0 0.5rem;
      font: var(--tui-typography-body-s);
      color: var(--tui-text-secondary);
    }

    .orphan {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 0.5rem;
      padding: 0.375rem 0;
      border-block-start: 1px solid var(--tui-border-normal);
    }

    .orphan__name {
      display: inline-flex;
      align-items: center;
      gap: 0.25rem;
      overflow-wrap: anywhere;
    }

    .orphan__text {
      display: flex;
      flex-direction: column;
      gap: 0.125rem;
      min-inline-size: 0;
    }

    .orphan__hint {
      font: var(--tui-typography-body-s);
      color: var(--tui-text-secondary);
    }

    .orphan__found {
      display: inline-flex;
      align-items: center;
      gap: 0.25rem;
      font: var(--tui-typography-body-s);
      color: var(--tui-text-positive);
    }

    .checking {
      display: flex;
      flex-direction: column;
      gap: 0.375rem;
      margin-block-end: 0.5rem;
      font: var(--tui-typography-body-s);
      color: var(--tui-text-secondary);
    }

    .orphan__select {
      max-inline-size: 22rem;
      padding: 0.375rem 0.5rem;
      border: 1px solid var(--tui-border-normal);
      border-radius: var(--tui-radius-s);
      background: var(--tui-background-base);
      font: inherit;
    }

    .skipped summary {
      cursor: pointer;
      color: var(--tui-text-secondary);
    }

    .skipped ul {
      margin: 0.5rem 0 0;
      padding-inline-start: 1.25rem;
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
export class FolderUploadDialog {
  protected readonly context = injectContext<TuiDialogContext<readonly UploadRequest[] | null, FolderUploadData>>();
  protected readonly plan = this.context.data.plan;

  /** Снятые файлы. */
  private readonly off = signal<ReadonlySet<string>>(new Set());
  /** Подпись без файла → выбранный файл (ключ строки). */
  protected readonly assigned = signal<ReadonlyMap<string, string>>(new Map());

  /** Ход сверки подписей с содержимым файлов; null - не идёт. */
  protected readonly checking = signal<MatchProgress | null>(null);
  protected readonly checked = signal(false);
  protected readonly infos = signal<ReadonlyMap<string, SignatureInfo | null>>(new Map());
  /** Подпись → файл, найденный по хэшу. */
  protected readonly byContent = signal<ReadonlyMap<string, string>>(new Map());
  /** Подписи, файл для которых человек выбрал сам, - сверка их не трогает. */
  private readonly manual = new Set<string>();
  private cancelled = false;

  constructor() {
    inject(DestroyRef).onDestroy(() => (this.cancelled = true));
    if (this.plan.orphans.length > 0) void this.checkContent();
  }

  protected readonly totalSignatures = computed(() => this.plan.items.reduce((sum, item) => sum + item.signatures.length, 0) + this.plan.orphans.length);
  protected readonly existingCount = computed(() => this.plan.items.filter((item) => item.existing).length);

  private readonly rows = computed<readonly Row[]>(() => {
    const assigned = this.assigned();
    return this.plan.items.map((item) => {
      const extra = this.plan.orphans.filter((orphan) => assigned.get(orphan.path) === item.key);
      const taken = new Set(item.present.map((name) => name.toLowerCase()));
      const signatures: PlanSignature[] = [];
      for (const signature of [...item.signatures, ...extra]) {
        const key = signature.name.toLowerCase();
        if (taken.has(key)) continue;
        taken.add(key);
        signatures.push(signature);
      }
      return { item, signatures, done: item.existing !== null && signatures.length === 0 };
    });
  });

  protected readonly groups = computed<readonly Group[]>(() => {
    const map = new Map<string, Row[]>();
    for (const row of this.rows()) map.set(row.item.folder, [...(map.get(row.item.folder) ?? []), row]);
    return [...map].map(([folder, rows]) => ({ folder, rows }));
  });

  protected readonly summary = computed(() => {
    const rows = this.rows().filter((row) => this.isOn(row));
    return { files: rows.filter((row) => !row.item.existing).length, signatures: rows.reduce((sum, row) => sum + row.signatures.length, 0) };
  });

  protected isOn(row: Row): boolean {
    return !row.done && !this.off().has(row.item.key);
  }

  protected toggle(key: string): void {
    this.off.update((set) => {
      const next = new Set(set);
      if (!next.delete(key)) next.add(key);
      return next;
    });
  }

  protected assign(path: string, key: string): void {
    this.manual.add(path);
    this.set(path, key);
  }

  private set(path: string, key: string): void {
    this.assigned.update((map) => {
      const next = new Map(map);
      if (key) next.set(path, key);
      else next.delete(path);
      return next;
    });
  }

  private async checkContent(): Promise<void> {
    this.checking.set({ done: 0, total: 0 });
    try {
      const result = await matchByContent(
        this.plan.orphans,
        this.plan.items.map((item) => ({ key: item.key, blob: item.blob, signed: item.signatures.length > 0 || item.present.length > 0 })),
        (progress) => this.checking.set(progress),
        () => this.cancelled,
      );
      if (this.cancelled) return;
      this.infos.set(result.info);
      this.byContent.set(result.matches);
      for (const [path, key] of result.matches) if (!this.manual.has(path)) this.set(path, key);
      this.checked.set(true);
    } finally {
      this.checking.set(null);
    }
  }

  protected percent(progress: MatchProgress): number {
    return progress.total > 0 ? Math.floor((progress.done / progress.total) * 100) : 0;
  }

  /** «Иванов Иван Иванович (ООО «Проект»), 28.10.2024» - по всем подписантам. */
  protected signers(path: string): string {
    return (this.infos().get(path)?.signers ?? [])
      .filter((signer) => signer.name)
      .map((signer) => [signer.name + (signer.organization ? ` (${signer.organization})` : ''), signer.signedAt?.toLocaleDateString('ru-RU')].filter(Boolean).join(', '))
      .join('; ');
  }

  /** Сначала подходящие по имени, затем все остальные файлы папки. */
  protected options(candidates: readonly string[]): readonly string[] {
    const all = this.plan.items.map((item) => item.key);
    return [...candidates, ...all.filter((key) => !candidates.includes(key))];
  }

  protected submit(): void {
    const requests = this.rows()
      .filter((row) => this.isOn(row))
      .map((row) => ({ blob: row.item.blob, folder: row.item.folder, signatures: row.signatures.map((signature) => signature.blob), existing: row.item.existing }));
    this.cancelled = true;
    this.context.completeWith(requests);
  }
}
