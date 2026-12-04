import { Component, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { TuiButton, TuiDialogContext, TuiError, TuiIcon, TuiInput, tuiValidationErrorsProvider } from '@taiga-ui/core';
import { TuiButtonLoading, TuiPassword } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { MembersApi } from '../../core/api/api';
import { User } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';

@Component({
  selector: 'app-reset-password-dialog',
  imports: [ReactiveFormsModule, TuiButton, TuiButtonLoading, TuiError, TuiIcon, TuiInput, TuiPassword],
  providers: [
    tuiValidationErrorsProvider({
      required: 'Заполните поле',
      minlength: ({ requiredLength }: { requiredLength: number }) => `Не короче ${requiredLength} символов`,
      server: (message: string) => message,
    }),
  ],
  template: `
    <form class="form" (ngSubmit)="submit()">
      <p class="lead">Новый пароль для {{ context.data.fullName }} ({{ context.data.login }}). Текущие сеансы участника будут завершены.</p>
      <tui-textfield>
        <label tuiLabel for="r-password">Новый пароль</label>
        <input id="r-password" tuiInput type="password" [formControl]="password" autocomplete="new-password" />
        <tui-icon tuiPassword />
      </tui-textfield>
      <tui-error [formControl]="password" />
      <div class="actions">
        <button tuiButton type="button" appearance="secondary" (click)="context.completeWith(false)">Отмена</button>
        <button tuiButton type="submit" [loading]="busy()">Задать пароль</button>
      </div>
    </form>
  `,
  styles: `
    .form { display: grid; gap: 0.75rem; }
    .lead { margin: 0; color: var(--tui-text-secondary); }
    .actions { display: flex; justify-content: flex-end; gap: 0.75rem; margin-top: 0.5rem; }
  `,
})
export class ResetPasswordDialog {
  private readonly api = inject(MembersApi);

  protected readonly context = injectContext<TuiDialogContext<boolean, User>>();
  protected readonly busy = signal(false);
  protected readonly password = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(8)] });

  protected async submit(): Promise<void> {
    if (this.password.invalid) {
      this.password.markAsTouched();
      return;
    }

    this.busy.set(true);
    try {
      await this.api.resetPassword(this.context.data.id, this.password.value);
      this.context.completeWith(true);
    } catch (error) {
      const problem = toProblem(error);
      this.password.setErrors({ server: Object.values(problem.fields)[0]?.[0] ?? problem.message });
      this.password.markAsTouched();
    } finally {
      this.busy.set(false);
    }
  }
}
