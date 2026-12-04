import { LostState } from '../../shared/brand/lost-state';
import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { TuiButton, TuiDataList, TuiDialogService, TuiDropdown, TuiIcon, TuiLoader, TuiNotificationService, TuiTitle } from '@taiga-ui/core';
import { TUI_CONFIRM, TuiBadge, TuiButtonLoading, TuiChevron, TuiChip, TuiConfirmData, TuiTabs } from '@taiga-ui/kit';
import { TuiHeader } from '@taiga-ui/layout';
import { PolymorpheusComponent } from '@taiga-ui/polymorpheus';
import { firstValueFrom } from 'rxjs';
import { ChecksApi, NoteApi, WorkspacesApi } from '../../core/api/api';
import { PROJECT_TYPES, ProjectStatus, Workspace } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';
import { SessionStore } from '../../core/auth/session.store';
import { EditProjectDialog } from './edit-project.dialog';
import { TransferProjectData, TransferProjectDialog } from './transfer-project.dialog';
import { WorkspaceStore } from './workspace.store';

@Component({
  selector: 'app-workspace-page',
  imports: [
    LostState,
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    TuiBadge,
    TuiButton,
    TuiButtonLoading,
    TuiChevron,
    TuiChip,
    TuiDataList,
    TuiDropdown,
    TuiHeader,
    TuiIcon,
    TuiLoader,
    TuiTabs,
    TuiTitle,
  ],
  providers: [WorkspaceStore],
  templateUrl: './workspace.page.html',
  styleUrl: './workspace.page.scss',
})
export class WorkspacePage {
  private readonly api = inject(WorkspacesApi);
  private readonly checks = inject(ChecksApi);
  private readonly noteApi = inject(NoteApi);
  private readonly router = inject(Router);
  private readonly dialogs = inject(TuiDialogService);
  private readonly notifications = inject(TuiNotificationService);
  private readonly session = inject(SessionStore);

  protected readonly store = inject(WorkspaceStore);

  /** Из адреса страницы. */
  readonly id = input.required<string>();

  protected readonly types = PROJECT_TYPES;
  protected readonly checking = signal(false);
  protected readonly downloadOpen = signal(false);
  protected readonly menuOpen = signal(false);

  protected readonly workspace = this.store.value;
  protected readonly notFound = computed(() => {
    const error = this.store.workspace.error();
    return error ? toProblem(error).status === 404 : false;
  });

  protected readonly isAdmin = this.session.isAdmin;
  protected readonly me = this.session.user;

  constructor() {
    effect(() => this.store.id.set(this.id()));
  }

  protected previewUrl(id: string): string {
    return this.noteApi.previewUrl(id);
  }

  protected xmlUrl(id: string): string {
    return this.noteApi.xmlUrl(id);
  }

  protected packageUrl(id: string, all: boolean): string {
    return this.noteApi.packageUrl(id, all);
  }

  protected async check(project: Workspace): Promise<void> {
    this.checking.set(true);

    try {
      const report = await this.checks.run(project.id);
      this.store.noteChanged();
      this.notifications
        .open(report.isValid ? 'Записка соответствует формату' : `Найдено ошибок: ${report.total}`, {
          appearance: report.isValid ? 'positive' : 'warning',
          label: 'Проверка завершена',
        })
        .subscribe();
      if (!report.isValid) await this.router.navigate(['/projects', project.id, 'checks']);
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative', label: 'Проверка не выполнена' }).subscribe();
    } finally {
      this.checking.set(false);
    }
  }

  protected edit(project: Workspace): void {
    this.menuOpen.set(false);
    this.dialogs
      .open<Workspace | undefined>(new PolymorpheusComponent(EditProjectDialog), { label: 'Сведения о проекте', size: 'm', data: project })
      .subscribe((updated) => {
        if (updated) this.store.set(updated);
      });
  }

  protected transfer(project: Workspace): void {
    this.menuOpen.set(false);
    this.dialogs
      .open<Workspace | undefined>(new PolymorpheusComponent(TransferProjectDialog), {
        label: 'Передать проект',
        size: 's',
        data: { project, isAdmin: this.isAdmin() } satisfies TransferProjectData,
      })
      .subscribe((moved) => {
        if (!moved) return;
        this.notifications.open(`Проект передан: ${moved.owner.name}`, { appearance: 'positive' }).subscribe();

        // Свой закрытый проект после передачи больше не виден - возвращаемся к списку.
        if (this.isAdmin() || moved.isPublic) this.store.set(moved);
        else void this.router.navigate(['/projects']);
      });
  }

  protected async stage(project: Workspace, status: ProjectStatus): Promise<void> {
    this.menuOpen.set(false);

    if (status === 'Done') {
      const ok = await this.confirm(
        'Завершить проект?',
        project.errorCount > 0 || !project.validatedAt
          ? 'Записка ещё не проверена или содержит ошибки. После завершения проект доступен только для чтения; вернуть его в работу может администратор.'
          : 'После завершения проект доступен только для чтения; вернуть его в работу может администратор.',
        'Завершить',
        'primary',
      );
      if (!ok) return;
    }

    try {
      this.store.set(await this.api.setStage(project.id, status));
      const text = { Done: 'Проект завершён', Template: 'Проект стал шаблоном', Draft: 'Проект снова в работе' }[status];
      this.notifications.open(text, { appearance: 'positive' }).subscribe();
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative' }).subscribe();
    }
  }

  protected async trash(project: Workspace): Promise<void> {
    this.menuOpen.set(false);
    const ok = await this.confirm('Переместить в корзину?', `Проект «${project.name}» можно будет восстановить из корзины.`, 'В корзину', 'primary-destructive');
    if (!ok) return;

    try {
      await this.api.trash(project.id);
      this.notifications.open(`«${project.name}» перемещён в корзину`, { appearance: 'positive' }).subscribe();
      await this.router.navigate(['/projects']);
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative' }).subscribe();
    }
  }

  private confirm(label: string, content: string, yes: string, appearance: string): Promise<boolean> {
    return firstValueFrom(
      this.dialogs.open<boolean>(TUI_CONFIRM, { label, size: 's', data: { content, yes, no: 'Отмена', appearance: [appearance, 'secondary'] } satisfies TuiConfirmData }),
      { defaultValue: false },
    );
  }
}
