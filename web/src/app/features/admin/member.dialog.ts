import { Component, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { TuiButton, TuiDialogContext, TuiError, TuiIcon, TuiInput, tuiValidationErrorsProvider } from '@taiga-ui/core';
import { TuiButtonLoading, TuiPassword, TuiSegmented } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { MembersApi } from '../../core/api/api';
import { User, UserRole } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';

/** Новый участник или правка существующего. */
@Component({
  selector: 'app-member-dialog',
  imports: [ReactiveFormsModule, TuiButton, TuiButtonLoading, TuiError, TuiIcon, TuiInput, TuiPassword, TuiSegmented],
  providers: [
    tuiValidationErrorsProvider({
      required: 'Заполните поле',
      email: 'Неверный адрес почты',
      minlength: ({ requiredLength }: { requiredLength: number }) => `Не короче ${requiredLength} символов`,
      maxlength: ({ requiredLength }: { requiredLength: number }) => `Не длиннее ${requiredLength} символов`,
      pattern: 'Только латинские буквы, цифры и знаки . _ -',
      server: (message: string) => message,
    }),
  ],
  template: `
    <form class="form" [formGroup]="form" (ngSubmit)="submit()">
      @if (!user) {
        <div class="pair">
          <div>
            <tui-textfield>
              <label tuiLabel for="m-login">Логин</label>
              <input id="m-login" tuiInput formControlName="login" autocomplete="off" autocapitalize="none" spellcheck="false" />
            </tui-textfield>
            <tui-error formControlName="login" />
          </div>
          <div>
            <tui-textfield>
              <label tuiLabel for="m-password">Пароль</label>
              <input id="m-password" tuiInput type="password" formControlName="password" autocomplete="new-password" />
              <tui-icon tuiPassword />
            </tui-textfield>
            <tui-error formControlName="password" />
          </div>
        </div>
      }

      <div class="triple">
        <div>
          <tui-textfield>
            <label tuiLabel for="m-last">Фамилия</label>
            <input id="m-last" tuiInput formControlName="lastName" autocomplete="off" />
          </tui-textfield>
          <tui-error formControlName="lastName" />
        </div>
        <div>
          <tui-textfield>
            <label tuiLabel for="m-first">Имя</label>
            <input id="m-first" tuiInput formControlName="firstName" autocomplete="off" />
          </tui-textfield>
          <tui-error formControlName="firstName" />
        </div>
        <div>
          <tui-textfield>
            <label tuiLabel for="m-middle">Отчество</label>
            <input id="m-middle" tuiInput formControlName="middleName" autocomplete="off" />
          </tui-textfield>
          <tui-error formControlName="middleName" />
        </div>
      </div>

      <div class="pair">
        <div>
          <tui-textfield>
            <label tuiLabel for="m-email">E-mail</label>
            <input id="m-email" tuiInput type="email" formControlName="email" autocomplete="off" />
          </tui-textfield>
          <tui-error formControlName="email" />
        </div>
        <div>
          <tui-textfield>
            <label tuiLabel for="m-phone">Телефон</label>
            <input id="m-phone" tuiInput type="tel" formControlName="phone" autocomplete="off" />
          </tui-textfield>
          <tui-error formControlName="phone" />
        </div>
      </div>

      <div class="role">
        <span class="role__label">Роль</span>
        <tui-segmented size="s" [activeItemIndex]="form.controls.role.value === 'Admin' ? 1 : 0" (activeItemIndexChange)="form.controls.role.setValue($event === 1 ? 'Admin' : 'User')">
          <button type="button">Пользователь</button>
          <button type="button">Администратор</button>
        </tui-segmented>
        <span class="role__hint">
          {{ form.controls.role.value === 'Admin' ? 'Все проекты, участники и форматы записки' : 'Свои проекты и проекты, открытые коллегами' }}
        </span>
      </div>

      @if (error(); as message) {
        <p class="error" role="alert">{{ message }}</p>
      }

      <div class="actions">
        <button tuiButton type="button" appearance="secondary" (click)="context.completeWith(false)">Отмена</button>
        <button tuiButton type="submit" [loading]="busy()">{{ user ? 'Сохранить' : 'Добавить' }}</button>
      </div>
    </form>
  `,
  styles: `
    .form { display: grid; gap: 0.75rem; }
    .pair { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; }
    .triple { display: grid; grid-template-columns: repeat(3, 1fr); gap: 0.75rem; }
    .role { display: grid; gap: 0.375rem; justify-items: start; }
    .role__label { font-weight: 600; }
    .role__hint { color: var(--tui-text-secondary); font: var(--tui-typography-body-s); }
    .error { margin: 0; color: var(--tui-text-negative); }
    .actions { display: flex; justify-content: flex-end; gap: 0.75rem; margin-top: 0.5rem; }
    @media (max-width: 36rem) { .pair, .triple { grid-template-columns: 1fr; } }
  `,
})
export class MemberDialog {
  private readonly api = inject(MembersApi);

  protected readonly context = injectContext<TuiDialogContext<boolean, User | null>>();
  protected readonly user = this.context.data;
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = new FormGroup({
    login: new FormControl('', { nonNullable: true, validators: this.user ? [] : [Validators.required, Validators.minLength(3), Validators.maxLength(64), Validators.pattern(/^[A-Za-z0-9._-]+$/)] }),
    password: new FormControl('', { nonNullable: true, validators: this.user ? [] : [Validators.required, Validators.minLength(8)] }),
    lastName: new FormControl(this.user?.lastName ?? '', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
    firstName: new FormControl(this.user?.firstName ?? '', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
    middleName: new FormControl(this.user?.middleName ?? '', { nonNullable: true, validators: Validators.maxLength(100) }),
    email: new FormControl(this.user?.email ?? '', { nonNullable: true, validators: [Validators.email, Validators.maxLength(256)] }),
    phone: new FormControl(this.user?.phone ?? '', { nonNullable: true, validators: Validators.maxLength(32) }),
    role: new FormControl<UserRole>(this.user?.role ?? 'User', { nonNullable: true }),
  });

  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    try {
      const value = this.form.getRawValue();
      const fields = {
        lastName: value.lastName.trim(),
        firstName: value.firstName.trim(),
        middleName: value.middleName.trim() || null,
        email: value.email.trim() || null,
        phone: value.phone.trim() || null,
        role: value.role,
      };

      if (this.user) await this.api.update(this.user.id, fields);
      else await this.api.create(value.login.trim(), value.password, fields);

      this.context.completeWith(true);
    } catch (error) {
      const problem = toProblem(error);
      let shown = false;
      for (const [field, messages] of Object.entries(problem.fields)) {
        const control = this.form.get(field);
        if (control) {
          control.setErrors({ server: messages[0] });
          control.markAsTouched();
          shown = true;
        }
      }
      if (!shown) this.error.set(problem.message);
    } finally {
      this.busy.set(false);
    }
  }
}
