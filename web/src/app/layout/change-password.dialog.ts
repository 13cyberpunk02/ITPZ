import { Component, inject, signal } from '@angular/core';
import { AbstractControl, FormControl, FormGroup, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { TuiButton, TuiDialogContext, TuiError, TuiIcon, TuiInput, TuiNotificationService, tuiValidationErrorsProvider } from '@taiga-ui/core';
import { TuiButtonLoading, TuiPassword } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { SessionApi } from '../core/api/api';
import { toProblem } from '../core/api/problem';

function sameAsNew(control: AbstractControl): ValidationErrors | null {
  const form = control.parent as FormGroup | null;
  return form && control.value !== form.get('newPassword')?.value ? { mismatch: true } : null;
}

@Component({
  selector: 'app-change-password-dialog',
  imports: [ReactiveFormsModule, TuiButton, TuiButtonLoading, TuiError, TuiIcon, TuiInput, TuiPassword],
  providers: [
    tuiValidationErrorsProvider({
      required: 'Заполните поле',
      minlength: ({ requiredLength }: { requiredLength: number }) => `Не короче ${requiredLength} символов`,
      mismatch: 'Пароли не совпадают',
      server: (message: string) => message,
    }),
  ],
  template: `
    <form class="form" [formGroup]="form" (ngSubmit)="submit()">
      <tui-textfield>
        <label tuiLabel for="current">Текущий пароль</label>
        <input id="current" tuiInput type="password" formControlName="currentPassword" autocomplete="current-password" />
        <tui-icon tuiPassword />
      </tui-textfield>
      <tui-error formControlName="currentPassword" />

      <tui-textfield>
        <label tuiLabel for="new">Новый пароль</label>
        <input id="new" tuiInput type="password" formControlName="newPassword" autocomplete="new-password" />
        <tui-icon tuiPassword />
      </tui-textfield>
      <tui-error formControlName="newPassword" />

      <tui-textfield>
        <label tuiLabel for="repeat">Повторите новый пароль</label>
        <input id="repeat" tuiInput type="password" formControlName="repeat" autocomplete="new-password" />
        <tui-icon tuiPassword />
      </tui-textfield>
      <tui-error formControlName="repeat" />

      <div class="actions">
        <button tuiButton type="button" appearance="secondary" (click)="context.completeWith()">Отмена</button>
        <button tuiButton type="submit" [loading]="busy()">Сменить</button>
      </div>
    </form>
  `,
  styles: `
    .form { display: grid; gap: 0.75rem; }
    .actions { display: flex; justify-content: flex-end; gap: 0.75rem; margin-top: 0.5rem; }
  `,
})
export class ChangePasswordDialog {
  private readonly api = inject(SessionApi);
  private readonly notifications = inject(TuiNotificationService);

  protected readonly context = injectContext<TuiDialogContext<void>>();
  protected readonly busy = signal(false);

  protected readonly form = new FormGroup({
    currentPassword: new FormControl('', { nonNullable: true, validators: Validators.required }),
    newPassword: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.minLength(8)] }),
    repeat: new FormControl('', { nonNullable: true, validators: [Validators.required, sameAsNew] }),
  });

  protected async submit(): Promise<void> {
    this.form.controls.repeat.updateValueAndValidity();

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.busy.set(true);

    try {
      const { currentPassword, newPassword } = this.form.getRawValue();
      await this.api.changePassword(currentPassword, newPassword);
      this.notifications.open('Пароль изменён', { appearance: 'positive' }).subscribe();
      this.context.completeWith();
    } catch (error) {
      const problem = toProblem(error);
      const control = problem.status === 401 ? this.form.controls.currentPassword : this.form.controls.newPassword;
      control.setErrors({ server: problem.status === 401 ? 'Текущий пароль указан неверно' : problem.message });
      control.markAsTouched();
    } finally {
      this.busy.set(false);
    }
  }
}
