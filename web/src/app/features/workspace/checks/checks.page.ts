import { Component, computed, effect, inject, resource, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TuiButton, TuiIcon, TuiLoader, TuiNotificationService } from '@taiga-ui/core';
import { TuiBadge, TuiButtonLoading } from '@taiga-ui/kit';
import { TuiBlockStatus } from '@taiga-ui/layout';
import { ChecksApi } from '../../../core/api/api';
import { CheckProblem } from '../../../core/api/models';
import { toProblem } from '../../../core/api/problem';
import { AgoPipe, FullDatePipe, PluralPipe } from '../../../shared/text';
import { WorkspaceStore } from '../workspace.store';

interface Group {
  readonly section: string;
  readonly label: string;
  readonly problems: readonly CheckProblem[];
}

/** Вкладка «Проверка»: ошибки последней проверки по разделам; каждая ведёт к месту в записке. */
@Component({
  selector: 'app-checks-page',
  imports: [AgoPipe, FullDatePipe, PluralPipe, RouterLink, TuiBadge, TuiBlockStatus, TuiButton, TuiButtonLoading, TuiIcon, TuiLoader],
  templateUrl: './checks.page.html',
  styleUrl: './checks.page.scss',
})
export class ChecksPage {
  private readonly api = inject(ChecksApi);
  private readonly notifications = inject(TuiNotificationService);
  protected readonly store = inject(WorkspaceStore);

  protected readonly running = signal(false);

  protected readonly report = resource({
    params: () => ({ id: this.store.id() ?? undefined, version: this.store.noteVersion() }),
    loader: ({ params }) => this.api.last(params.id!),
  });

  protected readonly groups = computed<readonly Group[]>(() => {
    const problems = this.report.value()?.problems ?? [];
    const groups = new Map<string, { label: string; problems: CheckProblem[] }>();

    for (const problem of problems) {
      const group = groups.get(problem.section) ?? { label: problem.sectionLabel, problems: [] };
      group.problems.push(problem);
      groups.set(problem.section, group);
    }

    return [...groups].map(([section, group]) => ({ section, ...group }));
  });

  protected async run(): Promise<void> {
    const id = this.store.id();
    if (!id) return;
    this.running.set(true);

    try {
      const report = await this.api.run(id);
      this.report.set(report);
      untracked(() => this.store.noteChanged());
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative', label: 'Проверка не выполнена' }).subscribe();
    } finally {
      this.running.set(false);
    }
  }
}
