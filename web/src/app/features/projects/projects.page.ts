import { Component, computed, effect, inject, input, linkedSignal, resource, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { TuiButton, TuiDataList, TuiDialogService, TuiDropdown, TuiIcon, TuiInput, TuiLoader, TuiNotificationService, TuiTitle } from '@taiga-ui/core';
import { TUI_CONFIRM, TuiBadge, TuiChip, TuiConfirmData, TuiPagination, TuiSegmented } from '@taiga-ui/kit';
import { TuiBlockStatus, TuiHeader } from '@taiga-ui/layout';
import { PolymorpheusComponent } from '@taiga-ui/polymorpheus';
import { firstValueFrom } from 'rxjs';
import { WorkspacesApi } from '../../core/api/api';
import { PROJECT_STATUSES, PROJECT_TYPES, ProjectStatus, Workspace, WorkspaceScope } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';
import { AgoPipe, FullDatePipe, PluralPipe } from '../../shared/text';
import { CreateProjectDialog } from './create-project.dialog';
import { RestoreProjectDialog } from './restore-project.dialog';

type View = 'projects' | 'templates' | 'trash';

const PAGE_SIZE = 25;

const SCOPES: readonly { readonly value: WorkspaceScope; readonly label: string }[] = [
  { value: 'Available', label: 'Все доступные' },
  { value: 'Mine', label: 'Мои' },
  { value: 'Shared', label: 'Открытые коллегами' },
];

const STATUSES: readonly { readonly value: ProjectStatus | null; readonly label: string }[] = [
  { value: null, label: 'Любой статус' },
  { value: 'Draft', label: 'В работе' },
  { value: 'Done', label: 'Завершённые' },
];

@Component({
  selector: 'app-projects-page',
  imports: [
    AgoPipe,
    FormsModule,
    FullDatePipe,
    PluralPipe,
    RouterLink,
    TuiBadge,
    TuiBlockStatus,
    TuiButton,
    TuiChip,
    TuiDataList,
    TuiDropdown,
    TuiHeader,
    TuiIcon,
    TuiInput,
    TuiLoader,
    TuiPagination,
    TuiSegmented,
    TuiTitle,
  ],
  templateUrl: './projects.page.html',
  styleUrl: './projects.page.scss',
})
export class ProjectsPage {
  private readonly api = inject(WorkspacesApi);
  private readonly router = inject(Router);
  private readonly dialogs = inject(TuiDialogService);
  private readonly notifications = inject(TuiNotificationService);

  /** Из data маршрута. */
  readonly view = input<View>('projects');

  protected readonly scopes = SCOPES;
  protected readonly statuses = STATUSES;
  protected readonly types = PROJECT_TYPES;
  protected readonly statusLabels = PROJECT_STATUSES;

  protected readonly search = linkedSignal({ source: this.view, computation: () => '' });
  protected readonly scopeIndex = linkedSignal({ source: this.view, computation: () => 0 });
  protected readonly statusIndex = linkedSignal({ source: this.view, computation: () => 0 });
  protected readonly page = linkedSignal({ source: this.view, computation: () => 0 });
  protected readonly menuFor = signal<string | null>(null);
  protected readonly busyId = signal<string | null>(null);

  /** Поиск применяется с небольшой задержкой, чтобы не отправлять запрос на каждую букву. */
  private readonly appliedSearch = signal('');

  protected readonly title = computed(() => ({ projects: 'Проекты', templates: 'Шаблоны', trash: 'Корзина' })[this.view()]);

  protected readonly list = resource({
    params: () => ({
      view: this.view(),
      search: this.appliedSearch(),
      scope: this.scopes[this.scopeIndex()].value,
      status: this.statuses[this.statusIndex()].value,
      page: this.page(),
    }),
    loader: ({ params }) =>
      this.api.list({
        scope: params.view === 'templates' ? 'Templates' : params.view === 'trash' ? 'Available' : params.scope,
        trash: params.view === 'trash',
        search: params.search,
        status: params.view === 'projects' ? params.status : null,
        page: params.page + 1,
        pageSize: PAGE_SIZE,
      }),
  });

  protected readonly pages = computed(() => {
    const total = this.list.value()?.total ?? 0;
    return Math.ceil(total / PAGE_SIZE);
  });

  protected readonly filtered = computed(() => this.appliedSearch() !== '' || (this.view() === 'projects' && (this.scopeIndex() > 0 || this.statusIndex() > 0)));

  protected readonly empty = computed<{ icon: string; title: string; text: string; action: 'reset' | 'create' | null }>(() => {
    if (this.filtered()) {
      return { icon: '@tui.search-x', title: 'Ничего не найдено', text: 'Попробуйте изменить запрос или сбросить фильтры.', action: 'reset' };
    }

    switch (this.view()) {
      case 'trash':
        return { icon: '@tui.trash-2', title: 'Корзина пуста', text: 'Сюда попадают проекты, удалённые из списка.', action: null };
      case 'templates':
        return { icon: '@tui.layout-template', title: 'Шаблонов пока нет', text: 'Любой проект можно сделать шаблоном на его странице.', action: null };
      default:
        return { icon: '@tui.folder-open', title: 'Проектов пока нет', text: 'Создайте первый проект - записка будет готова к заполнению сразу.', action: 'create' };
    }
  });

  constructor() {
    effect((onCleanup) => {
      const value = this.search().trim();
      const timer = setTimeout(() => {
        if (value !== this.appliedSearch()) {
          this.appliedSearch.set(value);
          this.page.set(0);
        }
      }, 300);
      onCleanup(() => clearTimeout(timer));
    });
  }

  protected setScope(index: number): void {
    this.scopeIndex.set(index);
    this.page.set(0);
  }

  protected setStatus(index: number): void {
    this.statusIndex.set(index);
    this.page.set(0);
  }

  protected resetFilters(): void {
    this.search.set('');
    this.appliedSearch.set('');
    this.scopeIndex.set(0);
    this.statusIndex.set(0);
    this.page.set(0);
  }

  protected create(templateId: string | null = null, fromFile = false): void {
    this.dialogs
      .open<Workspace | undefined>(new PolymorpheusComponent(CreateProjectDialog), {
        label: fromFile ? 'Проект из готовой записки' : 'Новый проект',
        size: 'm',
        data: { templateId, fromFile },
      })
      .subscribe((created) => {
        if (created) {
          void this.router.navigate(['/projects', created.id]);
        }
      });
  }

  /** Проект из резервной копии - с этого или другого сервера. */
  protected restoreBackup(): void {
    this.dialogs
      .open<Workspace | undefined>(new PolymorpheusComponent(RestoreProjectDialog), { label: 'Восстановление из резервной копии', size: 'm', dismissible: false })
      .subscribe((created) => {
        if (created) {
          void this.router.navigate(['/projects', created.id]);
        }
      });
  }

  protected async trash(project: Workspace): Promise<void> {
    await this.run(project, () => this.api.trash(project.id), `«${project.name}» перемещён в корзину`);
  }

  protected async restore(project: Workspace): Promise<void> {
    await this.run(project, () => this.api.restore(project.id), `«${project.name}» восстановлен`);
  }

  protected async purge(project: Workspace): Promise<void> {
    const confirmed = await firstValueFrom(
      this.dialogs.open<boolean>(TUI_CONFIRM, {
        label: 'Удалить навсегда?',
        size: 's',
        data: {
          content: `Проект «${project.name}», его записка и все загруженные файлы будут удалены без возможности восстановления.`,
          yes: 'Удалить',
          no: 'Отмена',
          appearance: 'primary-destructive',
        } satisfies TuiConfirmData,
      }),
      { defaultValue: false },
    );

    if (confirmed) {
      await this.run(project, () => this.api.purge(project.id), `«${project.name}» удалён`);
    }
  }

  private async run(project: Workspace, action: () => Promise<unknown>, done: string): Promise<void> {
    this.menuFor.set(null);
    this.busyId.set(project.id);

    try {
      await action();
      this.notifications.open(done, { appearance: 'positive' }).subscribe();
      this.list.reload();
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative', label: 'Не получилось' }).subscribe();
    } finally {
      this.busyId.set(null);
    }
  }
}
