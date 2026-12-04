import { Component, inject, resource, signal } from '@angular/core';
import { TuiButton, TuiDialogService, TuiIcon, TuiLoader, TuiNotificationService, TuiTitle } from '@taiga-ui/core';
import { TUI_CONFIRM, TuiButtonLoading, TuiChip, TuiConfirmData, TuiSwitch } from '@taiga-ui/kit';
import { TuiHeader } from '@taiga-ui/layout';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { FormatsApi } from '../../core/api/api';
import { Format } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';
import { AgoPipe, FullDatePipe, PluralPipe } from '../../shared/text';

@Component({
  selector: 'app-formats-page',
  imports: [AgoPipe, FormsModule, FullDatePipe, PluralPipe, TuiButton, TuiButtonLoading, TuiChip, TuiHeader, TuiIcon, TuiLoader, TuiSwitch, TuiTitle],
  templateUrl: './formats.page.html',
  styleUrl: './admin.scss',
  styles: `
    .upload { display: grid; gap: 1rem; margin-bottom: 1.5rem; padding: 1.25rem; border-radius: var(--tui-radius-l); background: var(--tui-background-base); box-shadow: var(--tui-shadow-small); }
    .upload h2 { margin: 0; font: var(--tui-typography-body-l); font-weight: 600; }
    .upload p { margin: 0; color: var(--tui-text-secondary); font: var(--tui-typography-body-s); }
    .slots { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; }
    .slot { display: flex; align-items: center; gap: 0.75rem; padding: 0.75rem 1rem; border: 2px dashed var(--tui-border-normal); border-radius: var(--tui-radius-m); cursor: pointer; }
    .slot_filled { border-style: solid; border-color: var(--tui-status-positive); }
    .slot span { display: grid; min-width: 0; }
    .slot small { overflow: hidden; color: var(--tui-text-secondary); text-overflow: ellipsis; white-space: nowrap; }
    .upload__actions { display: flex; gap: 0.75rem; justify-content: flex-end; }
    .switch { display: flex; align-items: center; gap: 0.5rem; cursor: pointer; font: var(--tui-typography-body-s); }
    @media (max-width: 40rem) { .slots { grid-template-columns: 1fr; } }
  `,
})
export class FormatsPage {
  private readonly api = inject(FormatsApi);
  private readonly dialogs = inject(TuiDialogService);
  private readonly notifications = inject(TuiNotificationService);

  protected readonly list = resource({ loader: () => this.api.list(false).then((formats) => [...formats].sort((a, b) => b.major - a.major || b.minor - a.minor)) });
  protected readonly xsd = signal<File | null>(null);
  protected readonly xsl = signal<File | null>(null);
  protected readonly uploading = signal(false);

  protected pick(kind: 'xsd' | 'xsl', input: HTMLInputElement): void {
    const file = input.files?.[0] ?? null;
    input.value = '';
    (kind === 'xsd' ? this.xsd : this.xsl).set(file);
  }

  protected async upload(): Promise<void> {
    const xsd = this.xsd();
    const xsl = this.xsl();
    if (!xsd || !xsl) return;

    this.uploading.set(true);
    try {
      const format = await this.api.upload(xsd, xsl);
      this.notifications.open(`Версия ${format.version} добавлена и доступна для новых проектов`, { appearance: 'positive' }).subscribe();
      this.xsd.set(null);
      this.xsl.set(null);
      this.list.reload();
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative', label: 'Версия не добавлена' }).subscribe();
    } finally {
      this.uploading.set(false);
    }
  }

  protected async setActive(format: Format, isActive: boolean): Promise<void> {
    try {
      await this.api.setActive(format.id, isActive);
      this.list.reload();
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative' }).subscribe();
      this.list.reload();
    }
  }

  protected async remove(format: Format): Promise<void> {
    const ok = await firstValueFrom(
      this.dialogs.open<boolean>(TUI_CONFIRM, {
        label: `Удалить версию ${format.version}?`,
        size: 's',
        data: { content: 'Схема и шаблон просмотра этой версии будут удалены.', yes: 'Удалить', no: 'Отмена', appearance: ['primary-destructive', 'secondary'] } satisfies TuiConfirmData,
      }),
      { defaultValue: false },
    );
    if (!ok) return;

    try {
      await this.api.remove(format.id);
      this.list.reload();
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative' }).subscribe();
    }
  }

  protected fileUrl(format: Format, kind: 'xsd' | 'xsl'): string {
    return this.api.fileUrl(format.id, kind);
  }
}
