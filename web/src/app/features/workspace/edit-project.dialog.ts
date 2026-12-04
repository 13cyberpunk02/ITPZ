import { Component, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { TuiButton, TuiDialogContext, TuiDropdown, TuiError, TuiInput, TuiNotificationService, tuiValidationErrorsProvider } from '@taiga-ui/core';
import { TuiButtonLoading, TuiChevron, TuiDataListWrapper, TuiSelect, TuiSwitch, TuiTextarea } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { WorkspacesApi } from '../../core/api/api';
import { PROJECT_TYPES, ProjectType, Workspace } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';

@Component({
  selector: 'app-edit-project-dialog',
  imports: [ReactiveFormsModule, TuiButton, TuiButtonLoading, TuiChevron, TuiDataListWrapper, TuiDropdown, TuiError, TuiInput, TuiSelect, TuiSwitch, TuiTextarea],
  providers: [
    tuiValidationErrorsProvider({
      required: 'Заполните поле',
      maxlength: ({ requiredLength }: { requiredLength: number }) => `Не длиннее ${requiredLength} символов`,
      server: (message: string) => message,
    }),
  ],
  template: `
    <form class="form" [formGroup]="form" (ngSubmit)="submit()">
      <tui-textfield>
        <label tuiLabel for="e-name">Наименование объекта</label>
        <input id="e-name" tuiInput formControlName="name" autocomplete="off" />
      </tui-textfield>
      <tui-error formControlName="name" />

      <div class="pair">
        <div>
          <tui-textfield>
            <label tuiLabel for="e-code">Шифр</label>
            <input id="e-code" tuiInput formControlName="code" autocomplete="off" />
          </tui-textfield>
          <tui-error formControlName="code" />
        </div>
        <tui-textfield tuiChevron [tuiTextfieldCleaner]="false" [stringify]="typeLabel">
          <label tuiLabel for="e-type">Вид объекта</label>
          <input id="e-type" tuiSelect formControlName="type" />
          <tui-data-list-wrapper *tuiDropdown [items]="typeValues" />
        </tui-textfield>
      </div>

      <tui-textfield>
        <label tuiLabel for="e-comment">Комментарий</label>
        <textarea id="e-comment" tuiTextarea formControlName="comment" [min]="2" [max]="6"></textarea>
      </tui-textfield>
      <tui-error formControlName="comment" />

      <label class="switch">
        <input tuiSwitch type="checkbox" formControlName="isPublic" />
        <span>Открыть коллегам <small>Другие пользователи смогут просматривать проект</small></span>
      </label>

      <div class="actions">
        <button tuiButton type="button" appearance="secondary" (click)="context.completeWith(undefined)">Отмена</button>
        <button tuiButton type="submit" [loading]="busy()">Сохранить</button>
      </div>
    </form>
  `,
  styles: `
    .form { display: grid; gap: 0.75rem; }
    .pair { display: grid; grid-template-columns: 2fr 3fr; gap: 0.75rem; }
    .switch { display: flex; gap: 0.75rem; align-items: flex-start; cursor: pointer; }
    .switch span { display: grid; }
    .switch small { color: var(--tui-text-secondary); }
    .actions { display: flex; justify-content: flex-end; gap: 0.75rem; margin-top: 0.5rem; }
    @media (max-width: 36rem) { .pair { grid-template-columns: 1fr; } }
  `,
})
export class EditProjectDialog {
  private readonly api = inject(WorkspacesApi);
  private readonly notifications = inject(TuiNotificationService);

  protected readonly context = injectContext<TuiDialogContext<Workspace | undefined, Workspace>>();
  protected readonly busy = signal(false);
  protected readonly typeValues = Object.keys(PROJECT_TYPES) as ProjectType[];
  protected readonly typeLabel = (type: ProjectType | null): string => (type ? PROJECT_TYPES[type] : '');

  private readonly project = this.context.data;

  protected readonly form = new FormGroup({
    name: new FormControl(this.project.name, { nonNullable: true, validators: [Validators.required, Validators.maxLength(500)] }),
    code: new FormControl(this.project.code ?? '', { nonNullable: true, validators: Validators.maxLength(100) }),
    type: new FormControl<ProjectType>(this.project.type, { nonNullable: true }),
    comment: new FormControl(this.project.comment ?? '', { nonNullable: true, validators: Validators.maxLength(2000) }),
    isPublic: new FormControl(this.project.isPublic, { nonNullable: true }),
  });

  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.busy.set(true);

    try {
      const value = this.form.getRawValue();
      const updated = await this.api.update(this.project.id, {
        name: value.name.trim(),
        code: value.code.trim() || null,
        comment: value.comment.trim() || null,
        type: value.type,
        isPublic: value.isPublic,
      });
      this.notifications.open('Сведения сохранены', { appearance: 'positive' }).subscribe();
      this.context.completeWith(updated);
    } catch (error) {
      const problem = toProblem(error);
      const [field, messages] = Object.entries(problem.fields)[0] ?? [];
      const control = field ? this.form.get(field) : null;
      if (control && messages) {
        control.setErrors({ server: messages[0] });
        control.markAsTouched();
      } else {
        this.notifications.open(problem.message, { appearance: 'negative' }).subscribe();
      }
    } finally {
      this.busy.set(false);
    }
  }
}
