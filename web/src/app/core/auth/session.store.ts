import { HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Service, signal } from '@angular/core';
import { SessionApi } from '../api/api';
import { User } from '../api/models';

/** Текущий пользователь. Сессия хранится в HttpOnly-куках, здесь - только сведения о пользователе. */
@Service()
export class SessionStore {
  private readonly api = inject(SessionApi);
  private restoring: Promise<User | null> | null = null;

  readonly user = signal<User | null>(null);
  readonly isAdmin = computed(() => this.user()?.role === 'Admin');

  /** Восстановить сессию по кукам (один запрос на всё приложение). */
  restore(): Promise<User | null> {
    this.restoring ??= this.api.me().then(
      (user) => {
        this.user.set(user);
        return user;
      },
      (error: unknown) => {
        this.restoring = null;

        if (error instanceof HttpErrorResponse && error.status === 401) {
          return null;
        }

        throw error;
      },
    );

    return this.restoring;
  }

  async login(login: string, password: string): Promise<User> {
    const user = await this.api.login(login, password);
    this.user.set(user);
    this.restoring = Promise.resolve(user);

    return user;
  }

  async logout(): Promise<void> {
    try {
      await this.api.logout();
    } finally {
      this.clear();
    }
  }

  clear(): void {
    this.user.set(null);
    this.restoring = null;
  }
}
