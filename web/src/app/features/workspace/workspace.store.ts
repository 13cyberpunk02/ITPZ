import { computed, inject, Injectable, resource, signal } from '@angular/core';
import { WorkspacesApi } from '../../core/api/api';
import { Workspace } from '../../core/api/models';

/** Состояние открытого проекта; общее для вкладок «Записка», «Файлы», «Проверка», «Сведения». */
@Injectable()
export class WorkspaceStore {
  private readonly api = inject(WorkspacesApi);

  readonly id = signal<string | null>(null);

  /** Увеличивается после каждого изменения записки - по нему обновляются оглавление и счётчики ошибок. */
  readonly noteVersion = signal(0);

  readonly workspace = resource({
    params: () => this.id() ?? undefined,
    loader: ({ params }) => this.api.get(params),
  });

  readonly value = computed<Workspace | undefined>(() => (this.workspace.hasValue() ? this.workspace.value() : undefined));
  readonly canEdit = computed(() => this.value()?.canEdit ?? false);
  readonly formatId = computed(() => this.value()?.format.id ?? null);

  set(workspace: Workspace): void {
    this.workspace.set(workspace);
  }

  /** Записка изменилась: обновить сведения проекта (число ошибок, дату) и зависимые части экрана. */
  noteChanged(): void {
    this.noteVersion.update((version) => version + 1);
    const id = this.id();
    if (id) {
      void this.api.get(id).then((workspace) => this.workspace.set(workspace), () => undefined);
    }
  }
}
