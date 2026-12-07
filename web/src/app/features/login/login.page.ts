import { Component, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { TuiButton, TuiError, TuiIcon, TuiInput, TuiTitle } from '@taiga-ui/core';
import { TuiButtonLoading, TuiPassword } from '@taiga-ui/kit';
import { TuiCardLarge, TuiHeader } from '@taiga-ui/layout';
import { toProblem } from '../../core/api/problem';
import { SessionStore } from '../../core/auth/session.store';
import { Embers } from '../../shared/brand/embers';
import { Blueprint } from './blueprint';
import { FlameMark } from '../../shared/brand/flame-mark';

@Component({
  selector: 'app-login-page',
  imports: [Blueprint, Embers, FlameMark, ReactiveFormsModule, TuiButton, TuiButtonLoading, TuiCardLarge, TuiError, TuiHeader, TuiIcon, TuiInput, TuiPassword, TuiTitle],
  templateUrl: './login.page.html',
  styleUrl: './login.page.scss',
})
export class LoginPage {
  private readonly session = inject(SessionStore);
  private readonly router = inject(Router);

  /** Куда вернуться после входа (из адреса страницы). */
  readonly back = input<string>();

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = new FormGroup({
    login: new FormControl('', { nonNullable: true, validators: Validators.required }),
    password: new FormControl('', { nonNullable: true, validators: Validators.required }),
  });

  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    try {
      const { login, password } = this.form.getRawValue();
      await this.session.login(login.trim(), password);
      const back = this.back();
      await this.router.navigateByUrl(back?.startsWith('/') && !back.startsWith('//') ? back : '/');
    } catch (error) {
      const problem = toProblem(error);
      this.error.set(problem.status === 401 ? 'Неверный логин или пароль' : problem.message);
      this.form.controls.password.reset();
    } finally {
      this.busy.set(false);
    }
  }
}
