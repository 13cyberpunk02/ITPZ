import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { TuiButton, TuiDialogService, TuiIcon, TuiNotificationService } from '@taiga-ui/core';
import { PolymorpheusComponent } from '@taiga-ui/polymorpheus';
import { firstValueFrom } from 'rxjs';
import { TuiBadge, TuiButtonLoading, TuiSegmented } from '@taiga-ui/kit';
import { ChecksApi } from '../../../core/api/api';
import { NoteView } from '../../../core/api/models';
import { toProblem } from '../../../core/api/problem';
import { SessionStore } from '../../../core/auth/session.store';
import { HereBar } from './here-bar';
import { NoteOutline } from './note-outline';
import { NoteSummaryData, NoteSummaryDialog, NoteSummaryTarget } from './note-summary.dialog';
import { WorkspaceStore } from '../workspace.store';
import { NoteSession } from './note-session';
import { SectionEditor } from './section-editor';

const VIEWS: readonly { readonly value: NoteView; readonly label: string; readonly icon: string }[] = [
  { value: 'Document', label: 'Документ', icon: '@tui.scroll-text' },
  { value: 'Steps', label: 'Пошагово', icon: '@tui.list-ordered' },
  { value: 'Sections', label: 'По разделам', icon: '@tui.folder-tree' },
];

/**
 * Вкладка «Записка» в одном из трёх видов (настройка пользователя):
 * «Документ» - вся записка одной страницей; «Пошагово» - мастер по разделам верхнего уровня;
 * «По разделам» - один раздел, вложенные открываются переходом (раздел - в адресе, ?section=…).
 */
@Component({
  selector: 'app-note-page',
  imports: [DatePipe, HereBar, NoteOutline, SectionEditor, TuiBadge, TuiButton, TuiButtonLoading, TuiIcon, TuiSegmented],
  providers: [NoteSession],
  templateUrl: './note.page.html',
  styleUrl: './note.page.scss',
})
export class NotePage {
  private readonly router = inject(Router);
  private readonly user = inject(SessionStore);
  private readonly notifications = inject(TuiNotificationService);
  protected readonly session = inject(NoteSession);
  private readonly checks = inject(ChecksApi);
  private readonly dialogs = inject(TuiDialogService);
  protected readonly store = inject(WorkspaceStore);
  /** Последнее место, к которому перешли кнопкой «К следующему незаполненному». */
  private lastProblem: { key: string; index: number } | null = null;
  protected readonly seeking = signal(false);
  private readonly editor = viewChild(SectionEditor);

  /** Из адреса страницы. */
  readonly section = input<string>();
  /** Место ошибки, к которому нужно прокрутить (переход со вкладки «Проверка»). */
  readonly focus = input<string>();
  /** Текущий шаг вида «Пошагово». */
  readonly step = input<string>();

  protected readonly views = VIEWS;
  protected readonly view = computed(() => this.user.settings().noteView);
  protected readonly viewIndex = computed(() => VIEWS.findIndex((view) => view.value === this.view()));
  protected readonly autoSave = computed(() => this.user.settings().autoSave);

  /** Раздел, выбранный в оглавлении вида «Документ» (для подсветки). */
  protected readonly current = signal<string | null>(null);

  protected readonly steps = computed(() => this.editor()?.steps() ?? []);
  protected readonly stepIndex = computed(() => {
    const index = Number(this.step() ?? 0);
    return Number.isInteger(index) && index >= 0 && index < Math.max(this.steps().length, 1) ? index : 0;
  });

  constructor() {
    // Переход к разделу по адресу (со вкладки «Проверка» или по ссылке) в видах «Документ» и «Пошагово».
    effect(() => {
      const section = this.section();
      const focus = this.focus() ?? null;
      const view = this.view();
      const steps = this.steps();
      if (!section || view === 'Sections') return;
      if (view === 'Steps' && steps.length === 0) return;

      untracked(() => {
        if (view === 'Steps') {
          const name = section.split('/').filter(Boolean)[1]?.replace(/\[\d+\]$/, '') ?? null;
          const index = Math.max(0, steps.findIndex((step) => step.name === name));
          void this.router.navigate([], { queryParams: { step: index || null, section: null, focus: null }, queryParamsHandling: 'merge', replaceUrl: true });
        } else {
          void this.router.navigate([], { queryParams: { section: null, focus: null }, queryParamsHandling: 'merge', replaceUrl: true });
        }
        this.current.set(section);
        this.session.go(section, focus);
      });
    });
  }

  protected async switchView(index: number): Promise<void> {
    const view = VIEWS[index]?.value;
    if (!view || view === this.view()) return;
    if (!(await this.session.saveAll())) return;

    try {
      await this.user.updateSettings({ noteView: view });
      void this.router.navigate([], { queryParams: { step: null }, queryParamsHandling: 'merge' });
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative', label: 'Вид не изменён' }).subscribe();
    }
  }

  /** Вид «По разделам»: открыть раздел переходом. */
  protected go(path: string | null): void {
    void this.router.navigate([], { queryParams: { section: path, focus: null }, queryParamsHandling: 'merge' });
  }

  /** Вид «Документ»: прокрутить к разделу из оглавления, раскрыв его. */
  protected scrollTo(path: string): void {
    this.current.set(path);
    if (path.split('/').filter(Boolean).length <= 1) {
      window.scrollTo({ top: 0, behavior: 'smooth' });
      return;
    }
    this.session.go(path);
  }

  protected async goStep(index: number): Promise<void> {
    if (index < 0 || index >= this.steps().length) return;
    await this.session.saveAll();
    await this.router.navigate([], { queryParams: { step: index || null }, queryParamsHandling: 'merge' });
    window.scrollTo({ top: 0, behavior: 'smooth' });
  }

  /**
   * К следующему незаполненному обязательному полю или ошибке - по порядку списка проверки, по кругу.
   * Если прошлое место уже исправлено, список сдвинулся: следующее оказывается на том же номере.
   */
  protected async next(): Promise<void> {
    const id = this.store.id();
    if (!id || this.seeking()) return;
    this.seeking.set(true);

    try {
      await this.session.saveAll();
      // Проверка заново: сохранённый отчёт может быть старым или его ещё нет.
      const problems = (await this.checks.run(id)).problems;
      this.store.noteChanged();
      if (problems.length === 0) {
        this.notifications.open('Незаполненных обязательных полей и ошибок нет.', { appearance: 'positive', label: 'Всё заполнено' }).subscribe();
        return;
      }

      const keyOf = (problem: { section: string; path: string; message: string }): string => `${problem.section}|${problem.path}|${problem.message}`;
      const last = this.lastProblem;
      const found = last ? problems.findIndex((problem) => keyOf(problem) === last.key) : -1;
      const index = found >= 0 ? (found + 1) % problems.length : last ? last.index % problems.length : 0;
      const target = problems[index];
      this.lastProblem = { key: keyOf(target), index };

      await this.router.navigate([], { queryParams: { section: target.section, focus: `${target.path}|${target.message}`, step: null }, queryParamsHandling: 'merge' });
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative', label: 'Не удалось перейти' }).subscribe();
    } finally {
      this.seeking.set(false);
    }
  }

  /** Сводка записки: что заполнено, что нет; выбранный раздел открывается. */
  protected async summary(): Promise<void> {
    const workspaceId = this.store.id();
    const formatId = this.store.formatId();
    if (!workspaceId || formatId === null) return;
    await this.session.saveAll();
    // Сводка - по свежей проверке: сохранённый отчёт может быть старым или его ещё нет.
    await this.checks.run(workspaceId).then(() => this.store.noteChanged(), () => undefined);

    const target = await firstValueFrom(
      this.dialogs.open<NoteSummaryTarget | undefined>(new PolymorpheusComponent(NoteSummaryDialog), {
        label: 'Сводка записки',
        size: 'l',
        data: { workspaceId, formatId } satisfies NoteSummaryData,
      }),
      { defaultValue: undefined },
    );
    if (!target) return;
    // Пока окно закрывается, прокрутка страницы ещё заблокирована: переходим, когда оно закроется.
    await new Promise((resolve) => setTimeout(resolve, 300));
    await this.router.navigate([], { queryParams: { section: target.section, focus: target.focus, step: null }, queryParamsHandling: 'merge' });
  }

  /** Для перехода с других вкладок: сохранить несохранённое во всех открытых разделах. */
  flush(): Promise<boolean> {
    return this.session.saveAll();
  }
}
