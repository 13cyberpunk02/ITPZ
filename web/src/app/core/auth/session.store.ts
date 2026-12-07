import { HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Service, signal } from '@angular/core';
import { SessionApi } from '../api/api';
import { User, UserSettings } from '../api/models';

const DEFAULT_SETTINGS: UserSettings = { noteView: 'Document', autoSave: true };

/** Текущий пользователь. Сессия хранится в HttpOnly-куках, здесь - только сведения о пользователе. */
@Service()
export class SessionStore {
  private readonly api = inject(SessionApi);
  private restoring: Promise<User | null> | null = null;

  readonly user = signal<User | null>(null);
  readonly isAdmin = computed(() => this.user()?.role === 'Admin');
  readonly settings = computed(() => this.user()?.settings ?? DEFAULT_SETTINGS);

  /** Изменить свои настройки: применяются сразу, на сервер уходят следом (при ошибке - откат). */
  async updateSettings(changes: Partial<UserSettings>): Promise<void> {
    const before = this.user();
    if (!before) return;

    const settings = { ...before.settings, ...changes };
    this.user.set({ ...before, settings });

    try {
      this.user.set(await this.api.saveSettings(settings));
    } catch (error) {
      this.user.set(before);
      throw error;
    }
  }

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
