import { Component, computed, effect, inject, resource, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TuiButton, TuiDialogService, TuiHint, TuiIcon, TuiInput, TuiLoader, TuiNotificationService } from '@taiga-ui/core';
import { TUI_CONFIRM, TuiChip, TuiConfirmData, TuiProgressBar } from '@taiga-ui/kit';
import { TuiBlockStatus } from '@taiga-ui/layout';
import { PolymorpheusComponent } from '@taiga-ui/polymorpheus';
import { firstValueFrom } from 'rxjs';
import { FilesApi } from '../../../core/api/api';
import { ProjectFile } from '../../../core/api/models';
import { toProblem } from '../../../core/api/problem';
import { AgoPipe, FileSizePipe, FullDatePipe, PluralPipe } from '../../../shared/text';
import { WorkspaceStore } from '../workspace.store';
import { planFolder } from './folder-plan';
import { FolderUploadData, FolderUploadDialog } from './folder-upload.dialog';
import { Upload, UploadRequest, Uploads } from './uploads';

const PART_SIZE = 8 * 1024 * 1024;

interface Folder {
  readonly name: string;
  readonly files: readonly ProjectFile[];
}

/** Вкладка «Файлы»: загрузка (перетаскиванием или выбором), подписи, скачивание, удаление. */
@Component({
  selector: 'app-files-page',
  imports: [
    AgoPipe,
    FileSizePipe,
    FormsModule,
    FullDatePipe,
    PluralPipe,
    TuiBlockStatus,
    TuiButton,
    TuiChip,
    TuiHint,
    TuiIcon,
    TuiInput,
    TuiLoader,
    TuiProgressBar,
  ],
  templateUrl: './files.page.html',
  styleUrl: './files.page.scss',
})
export class FilesPage {
  private readonly api = inject(FilesApi);
  private readonly dialogs = inject(TuiDialogService);
  private readonly notifications = inject(TuiNotificationService);
  protected readonly uploads = inject(Uploads);
  protected readonly store = inject(WorkspaceStore);

  protected readonly search = signal('');
  protected readonly folder = signal('');
  protected readonly dragging = signal(false);
  protected readonly busy = signal<string | null>(null);

  protected readonly files = resource({
    params: () => ({ id: this.store.id() ?? undefined, done: this.uploads.completed(), version: this.store.noteVersion() }),
    loader: ({ params }) => this.api.list(params.id!),
  });

  protected readonly queue = computed(() => this.uploads.items().filter((item) => item.workspaceId === this.store.id()));
  protected readonly canEdit = this.store.canEdit;

  protected readonly folders = computed(() => [...new Set((this.files.value() ?? []).map((file) => file.folder).filter(Boolean))].sort());

  protected readonly groups = computed<readonly Folder[]>(() => {
    const query = this.search().trim().toLowerCase();
    const files = (this.files.value() ?? []).filter((file) => !query || `${file.folder}/${file.name}`.toLowerCase().includes(query));
    const map = new Map<string, ProjectFile[]>();
    for (const file of files) {
      const list = map.get(file.folder) ?? [];
      list.push(file);
      map.set(file.folder, list);
    }
    return [...map].sort(([a], [b]) => a.localeCompare(b, 'ru')).map(([name, list]) => ({ name, files: list.sort((x, y) => x.name.localeCompare(y.name, 'ru')) }));
  });

  protected readonly totals = computed(() => {
    const files = this.files.value() ?? [];
    return { count: files.length, size: files.reduce((sum, file) => sum + file.size, 0), linked: files.filter((file) => file.status === 'Linked').length };
  });

  constructor() {
    // Убрать из очереди успешно завершённые загрузки, когда список файлов обновился.
    effect(() => {
      this.files.value();
      const id = this.store.id();
      if (id) untracked(() => setTimeout(() => this.uploads.clearFinished(id), 1500));
    });
  }

  protected pick(input: HTMLInputElement): void {
    const files = [...(input.files ?? [])];
    input.value = '';
    this.start(files);
  }

  /** Папка целиком: показать, какие файлы и с какими подписями загрузятся, и после подтверждения - загрузить. */
  protected async pickFolder(input: HTMLInputElement): Promise<void> {
    const files = [...(input.files ?? [])];
    input.value = '';
    const id = this.store.id();
    if (!id || files.length === 0) return;

    const base = this.folder().replace(/\\/g, '/').replace(/^\/+|\/+$/g, '').trim();
    const plan = planFolder(files, this.files.value() ?? [], base);
    if (plan.items.length === 0) {
      this.notifications.open('В папке нет файлов для загрузки', { appearance: 'warning' }).subscribe();
      return;
    }

    const requests = await firstValueFrom(
      this.dialogs.open<readonly UploadRequest[] | null>(new PolymorpheusComponent(FolderUploadDialog), {
        label: 'Загрузка папки',
        size: 'l',
        data: { plan } satisfies FolderUploadData,
      }),
      { defaultValue: null },
    );
    if (requests?.length) this.uploads.addMany(id, requests);
  }

  protected drop(event: DragEvent): void {
    event.preventDefault();
    this.dragging.set(false);
    if (!this.canEdit()) return;
    this.start([...(event.dataTransfer?.files ?? [])].filter((file) => file.size > 0 || file.type !== ''));
  }

  protected dragOver(event: DragEvent): void {
    if (!this.canEdit() || !event.dataTransfer?.types.includes('Files')) return;
    event.preventDefault();
    this.dragging.set(true);
  }

  private start(files: File[]): void {
    const id = this.store.id();
    if (!id || files.length === 0) return;
    const folder = this.folder().replace(/\\/g, '/').replace(/^\/+|\/+$/g, '').trim();
    this.uploads.add(id, files, folder);
  }

  protected resume(file: ProjectFile, input: HTMLInputElement): void {
    const blob = input.files?.[0];
    input.value = '';
    const id = this.store.id();
    if (!blob || !id) return;
    const error = this.uploads.resume(id, file, blob, PART_SIZE);
    if (error) this.notifications.open(error, { appearance: 'negative', label: 'Не получилось продолжить' }).subscribe();
  }

  protected async addSignature(file: ProjectFile, input: HTMLInputElement): Promise<void> {
    const blob = input.files?.[0];
    input.value = '';
    const id = this.store.id();
    if (!blob || !id) return;

    if (blob.size > 1024 * 1024) {
      this.notifications.open('Файл подписи не должен быть больше 1 МБ', { appearance: 'negative' }).subscribe();
      return;
    }

    await this.act(file.id, async () => {
      await this.api.addSignature(id, file.id, blob);
      this.notifications.open(`Подпись добавлена к «${file.name}»`, { appearance: 'positive' }).subscribe();
    });
  }

  protected async removeSignature(file: ProjectFile, signatureId: string, name: string): Promise<void> {
    const id = this.store.id();
    if (!id || !(await this.confirm('Удалить подпись?', `Подпись «${name}» будет удалена.`, 'Удалить'))) return;
    await this.act(file.id, () => this.api.removeSignature(id, file.id, signatureId));
  }

  protected async remove(file: ProjectFile): Promise<void> {
    const id = this.store.id();
    if (!id) return;
    const text = file.status === 'Uploading' ? `Загрузка «${file.name}» будет прервана, загруженная часть удалена.` : `Файл «${file.name}» и его подписи будут удалены.`;
    if (!(await this.confirm('Удалить файл?', text, 'Удалить'))) return;
    await this.act(file.id, () => this.api.remove(id, file.id));
  }

  protected downloadUrl(file: ProjectFile): string {
    return this.api.downloadUrl(this.store.id()!, file.id);
  }

  protected signatureUrl(file: ProjectFile, signatureId: string): string {
    return this.api.signatureUrl(this.store.id()!, file.id, signatureId);
  }

  protected percent(upload: Upload): number {
    return upload.size === 0 ? 100 : Math.floor((upload.sent / upload.size) * 100);
  }

  protected remaining(upload: Upload): string {
    if (upload.speed <= 0) return '';
    const seconds = Math.ceil((upload.size - upload.sent) / upload.speed);
    return seconds < 60 ? `осталось ~${seconds} с` : `осталось ~${Math.ceil(seconds / 60)} мин`;
  }

  protected icon(file: { name: string }): string {
    const extension = file.name.split('.').pop()?.toLowerCase() ?? '';
    if (['pdf', 'doc', 'docx', 'odt', 'rtf', 'txt'].includes(extension)) return '@tui.file-text';
    if (['xls', 'xlsx', 'ods', 'csv'].includes(extension)) return '@tui.file-spreadsheet';
    if (['png', 'jpg', 'jpeg', 'tif', 'tiff', 'bmp', 'gif'].includes(extension)) return '@tui.file-image';
    if (['zip', 'rar', '7z'].includes(extension)) return '@tui.file-archive';
    if (['xml', 'ifc', 'landxml', 'dwg', 'dxf'].includes(extension)) return '@tui.file-code';
    return '@tui.file';
  }

  private async act(fileId: string, action: () => Promise<unknown>): Promise<void> {
    this.busy.set(fileId);
    try {
      await action();
      this.files.reload();
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative', label: 'Не получилось' }).subscribe();
    } finally {
      this.busy.set(null);
    }
  }

  private confirm(label: string, content: string, yes: string): Promise<boolean> {
    return firstValueFrom(
      this.dialogs.open<boolean>(TUI_CONFIRM, { label, size: 's', data: { content, yes, no: 'Отмена', appearance: ['primary-destructive', 'secondary'] } satisfies TuiConfirmData }),
      { defaultValue: false },
    );
  }
}
