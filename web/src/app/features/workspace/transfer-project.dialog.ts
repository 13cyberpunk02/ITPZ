import { Component, computed, effect, inject, resource, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TuiButton, TuiDialogContext, TuiIcon, TuiInput, TuiLoader } from '@taiga-ui/core';
import { TuiAvatar, TuiButtonLoading } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { PeopleApi, Person, WorkspacesApi } from '../../core/api/api';
import { Workspace } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';

export interface TransferProjectData {
  readonly project: Workspace;
  /** Администратор видит любые проекты - ему не нужно предупреждение о потере доступа. */
  readonly isAdmin: boolean;
}

/** Передача проекта коллеге: поиск по ФИО или логину и выбор из списка. */
@Component({
  selector: 'app-transfer-project-dialog',
  imports: [FormsModule, TuiAvatar, TuiButton, TuiButtonLoading, TuiIcon, TuiInput, TuiLoader],
  template: `
    <div class="body">
      <p class="lead">
        Сейчас владелец - <strong>{{ project.owner.name }}</strong>. Новый владелец сможет изменять записку, файлы и сведения проекта.
      </p>

      <tui-textfield iconStart="@tui.search" [tuiTextfieldCleaner]="true">
        <label tuiLabel for="t-search">Кому передать</label>
        <input id="t-search" tuiInput placeholder="ФИО или логин" autocomplete="off" [(ngModel)]="search" />
      </tui-textfield>

      <tui-loader [loading]="people.isLoading()" class="list-wrap">
        <ul class="list" role="listbox" aria-label="Коллеги">
          @for (person of candidates(); track person.id) {
            <li
              class="person"
              role="option"
              tabindex="0"
              [class.person_on]="chosen()?.id === person.id"
              [attr.aria-selected]="chosen()?.id === person.id"
              (click)="chosen.set(person)"
              (keydown.enter)="chosen.set(person)"
              (keydown.space)="$event.preventDefault(); chosen.set(person)"
            >
              <span tuiAvatar size="s" [round]="true" appearance="secondary">{{ initials(person.name) }}</span>
              <span class="person__text">
                <span>{{ person.name }}</span>
                <small>{{ person.login }}</small>
              </span>
              @if (chosen()?.id === person.id) {
                <tui-icon icon="@tui.circle-check" class="person__mark" />
              }
            </li>
          } @empty {
            @if (!people.isLoading()) {
              <li class="empty">Никого не найдено</li>
            }
          }
        </ul>
      </tui-loader>

      @if (warning()) {
        <p class="warning">
          <tui-icon icon="@tui.triangle-alert" />
          Проект закрыт для коллег: после передачи вы перестанете его видеть. Чтобы сохранить просмотр, сначала откройте его коллегам в сведениях проекта.
        </p>
      }

      @if (error(); as message) {
        <p class="error" role="alert">{{ message }}</p>
      }

      <div class="actions">
        <button tuiButton type="button" appearance="secondary" (click)="context.completeWith(undefined)">Отмена</button>
        <button tuiButton type="button" [disabled]="!chosen()" [loading]="busy()" (click)="submit()">
          {{ chosen() ? 'Передать: ' + shortName(chosen()!.name) : 'Выберите коллегу' }}
        </button>
      </div>
    </div>
  `,
  styles: `
    .body { display: grid; gap: 0.75rem; }
    .lead { margin: 0; color: var(--tui-text-secondary); }
    .list-wrap { display: block; min-height: 6rem; }
    .list { display: grid; gap: 0.25rem; max-height: 18rem; margin: 0; padding: 0; overflow: auto; list-style: none; }
    .person { display: flex; align-items: center; gap: 0.75rem; padding: 0.5rem 0.75rem; border-radius: var(--tui-radius-m); cursor: pointer; outline: none; }
    .person:hover, .person:focus-visible { background: var(--tui-background-neutral-1); }
    .person_on { background: var(--tui-background-neutral-1); box-shadow: inset 0 0 0 2px var(--tui-background-accent-1); }
    .person__text { display: grid; flex: 1; min-width: 0; }
    .person__text small { color: var(--tui-text-secondary); }
    .person__mark { color: var(--tui-background-accent-1); }
    .empty { padding: 1.5rem; color: var(--tui-text-secondary); text-align: center; }
    .warning { display: flex; gap: 0.5rem; margin: 0; padding: 0.75rem; border-radius: var(--tui-radius-m); background: color-mix(in srgb, var(--tui-status-warning) 14%, transparent); font: var(--tui-typography-body-s); }
    .warning tui-icon { flex-shrink: 0; color: var(--tui-status-warning); }
    .error { margin: 0; color: var(--tui-text-negative); }
    .actions { display: flex; justify-content: flex-end; gap: 0.75rem; margin-top: 0.25rem; }
  `,
})
export class TransferProjectDialog {
  private readonly api = inject(WorkspacesApi);
  private readonly directory = inject(PeopleApi);

  protected readonly context = injectContext<TuiDialogContext<Workspace | undefined, TransferProjectData>>();
  protected readonly project = this.context.data.project;

  protected readonly search = signal('');
  private readonly applied = signal('');
  protected readonly chosen = signal<Person | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly people = resource({ params: () => this.applied(), loader: ({ params }) => this.directory.search(params) });
  protected readonly candidates = computed(() => (this.people.value() ?? []).filter((person) => person.id !== this.project.owner.id));
  protected readonly warning = computed(() => !!this.chosen() && !this.context.data.isAdmin && !this.project.isPublic);

  constructor() {
    effect((onCleanup) => {
      const value = this.search().trim();
      const timer = setTimeout(() => this.applied.set(value), 250);
      onCleanup(() => clearTimeout(timer));
    });
  }

  protected initials(name: string): string {
    const [last = '', first = ''] = name.split(' ');
    return (last.charAt(0) + first.charAt(0)).toUpperCase();
  }

  protected shortName(name: string): string {
    const [last, first, middle] = name.split(' ');
    return [last, first ? first.charAt(0) + '.' : '', middle ? middle.charAt(0) + '.' : ''].join(' ').trim();
  }

  protected async submit(): Promise<void> {
    const person = this.chosen();
    if (!person) return;

    this.busy.set(true);
    this.error.set(null);
    try {
      this.context.completeWith(await this.api.transfer(this.project.id, person.id));
    } catch (error) {
      this.error.set(toProblem(error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
