import { Component, computed, inject, resource, signal } from '@angular/core';
import { TuiButton, TuiDialogContext, TuiIcon, TuiLoader } from '@taiga-ui/core';
import { TuiButtonLoading } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { WorkspacesApi } from '../../core/api/api';
import { Format, Workspace } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';
import { PluralPipe } from '../../shared/text';

export interface UpgradeProjectData {
  readonly project: Workspace;
  /** Включённые версии, кроме текущей, новые - первыми. */
  readonly formats: readonly Format[];
}

/**
 * Перевод проекта на другую версию формата. Сначала показывает, что будет: сколько значений перенесётся,
 * что не перенесётся и сколько станет ошибок; переводит только по кнопке. Прежняя записка сохраняется.
 */
@Component({
  selector: 'app-upgrade-project-dialog',
  imports: [PluralPipe, TuiButton, TuiButtonLoading, TuiIcon, TuiLoader],
  template: `
    <div class="body">
      @if (formats.length > 1) {
        <div class="versions" role="radiogroup" aria-label="Версия формата">
          @for (format of formats; track format.id) {
            <button type="button" class="version" role="radio" [attr.aria-checked]="target() === format.id" [class.version_on]="target() === format.id" (click)="target.set(format.id)">
              {{ format.version }}
              @if (format.major * 100 + format.minor < current) { <small>более ранняя</small> }
            </button>
          }
        </div>
      }

      <tui-loader [loading]="preview.isLoading()" class="preview">
        @if (preview.error(); as error) {
          <p class="error" role="alert">{{ problem(error) }}</p>
        } @else if (preview.value(); as plan) {
          <p class="lead">
            Формат <strong>{{ plan.from.version }}</strong> → <strong>{{ plan.to.version }}</strong>.
            Записка переносится по новой схеме: всё, чему в ней есть место, остаётся как было.
          </p>

          <ul class="facts">
            <li class="fact fact_ok">
              <tui-icon icon="@tui.circle-check" />
              <span>Перенесётся {{ plan.moved | plural: 'заполненное значение' : 'заполненных значения' : 'заполненных значений' }}</span>
            </li>
            @if (plan.lost.length === 0) {
              <li class="fact fact_ok">
                <tui-icon icon="@tui.circle-check" />
                <span>Ничего не теряется</span>
              </li>
            } @else {
              <li class="fact fact_warn">
                <tui-icon icon="@tui.triangle-alert" />
                <span>{{ plan.lost.length | plural: 'значению' : 'значениям' : 'значениям' }} нет места в новой версии - они останутся в сохранённой копии</span>
              </li>
            }
            <li class="fact" [class.fact_warn]="plan.errorsAfter > plan.errorsBefore" [class.fact_ok]="plan.errorsAfter <= plan.errorsBefore">
              <tui-icon [icon]="plan.errorsAfter > plan.errorsBefore ? '@tui.list-todo' : '@tui.circle-check'" />
              <span>
                Ошибок проверки: {{ plan.errorsBefore }} → {{ plan.errorsAfter }}
                @if (plan.errorsAfter > plan.errorsBefore) { <small>новые обязательные поля нужно будет заполнить</small> }
              </span>
            </li>
          </ul>

          @if (plan.lost.length > 0) {
            <details class="lost" [open]="plan.lost.length <= 5">
              <summary>Что не перенесётся</summary>
              <table>
                <thead><tr><th>Раздел</th><th>Поле</th><th>Значение</th></tr></thead>
                <tbody>
                  @for (item of plan.lost; track item.path) {
                    <tr><td>{{ item.where }}</td><td>{{ item.label }}</td><td class="value">{{ item.value }}</td></tr>
                  }
                </tbody>
              </table>
            </details>
          }

          <p class="safe">
            <tui-icon icon="@tui.shield-check" />
            <span>
              Прежняя записка сохранится. Её можно будет скачать, а проект - вернуть на {{ plan.from.version }} одной кнопкой
              (правки, сделанные после перевода, при возврате не сохраняются).
            </span>
          </p>
        }
      </tui-loader>

      @if (error(); as message) {
        <p class="error" role="alert">{{ message }}</p>
      }

      <div class="actions">
        <button tuiButton type="button" appearance="secondary" (click)="context.completeWith(undefined)">Отмена</button>
        <button tuiButton type="button" iconStart="@tui.arrow-up-right" [disabled]="!preview.hasValue()" [loading]="busy()" (click)="submit()">
          Перевести на {{ targetVersion() }}
        </button>
      </div>
    </div>
  `,
  styles: `
    .body { display: grid; gap: 1rem; }
    .versions { display: flex; flex-wrap: wrap; gap: 0.5rem; }
    .version { display: grid; padding: 0.5rem 1rem; border: 1px solid var(--tui-border-normal); border-radius: var(--tui-radius-m); background: none; font: var(--tui-typography-body-m); cursor: pointer; }
    .version small { color: var(--tui-text-secondary); font: var(--tui-typography-body-xs); }
    .version_on { border-color: var(--tui-background-accent-1); box-shadow: inset 0 0 0 1px var(--tui-background-accent-1); }
    .preview { display: block; min-height: 8rem; }
    .lead { margin: 0 0 0.75rem; }
    .facts { display: grid; gap: 0.5rem; margin: 0; padding: 0; list-style: none; }
    .fact { display: flex; gap: 0.5rem; align-items: flex-start; }
    .fact small { display: block; color: var(--tui-text-secondary); font: var(--tui-typography-body-s); }
    .fact tui-icon { flex-shrink: 0; }
    .fact_ok tui-icon { color: var(--tui-status-positive); }
    .fact_warn tui-icon { color: var(--tui-status-warning); }
    .lost { margin-top: 0.75rem; }
    .lost summary { cursor: pointer; font-weight: 600; }
    .lost table { width: 100%; margin-top: 0.5rem; border-collapse: collapse; font: var(--tui-typography-body-s); }
    .lost th { color: var(--tui-text-secondary); font-weight: normal; text-align: left; }
    .lost th, .lost td { padding: 0.375rem 0.5rem; border-bottom: 1px solid var(--tui-border-normal); vertical-align: top; }
    .lost .value { overflow-wrap: anywhere; }
    .safe { display: flex; gap: 0.5rem; margin: 0.75rem 0 0; padding: 0.75rem; border-radius: var(--tui-radius-m); background: var(--tui-background-neutral-1); font: var(--tui-typography-body-s); }
    .safe tui-icon { flex-shrink: 0; color: var(--tui-status-positive); }
    .error { margin: 0; color: var(--tui-text-negative); }
    .actions { display: flex; justify-content: flex-end; gap: 0.75rem; }
  `,
})
export class UpgradeProjectDialog {
  private readonly api = inject(WorkspacesApi);

  protected readonly context = injectContext<TuiDialogContext<Workspace | undefined, UpgradeProjectData>>();
  protected readonly project = this.context.data.project;
  protected readonly formats = this.context.data.formats;
  protected readonly current = Number(this.project.format.version.replace('.', ''));

  protected readonly target = signal(this.formats[0]?.id ?? 0);
  protected readonly targetVersion = computed(() => this.formats.find((format) => format.id === this.target())?.version ?? '');
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly preview = resource({
    params: () => this.target() || undefined,
    loader: ({ params }) => this.api.upgradePreview(this.project.id, params),
  });

  protected problem(error: unknown): string {
    return toProblem(error).message;
  }

  protected async submit(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      this.context.completeWith(await this.api.upgrade(this.project.id, this.target()));
    } catch (error) {
      this.error.set(toProblem(error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
