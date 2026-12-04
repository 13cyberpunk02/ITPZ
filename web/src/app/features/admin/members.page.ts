import { Component, effect, inject, linkedSignal, resource, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TuiButton, TuiDataList, TuiDialogService, TuiDropdown, TuiInput, TuiLoader, TuiNotificationService, TuiTitle } from '@taiga-ui/core';
import { TuiAvatar, TuiChip, TuiPagination, TuiSegmented } from '@taiga-ui/kit';
import { TuiHeader } from '@taiga-ui/layout';
import { PolymorpheusComponent } from '@taiga-ui/polymorpheus';
import { MembersApi } from '../../core/api/api';
import { User } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';
import { SessionStore } from '../../core/auth/session.store';
import { AgoPipe, FullDatePipe, PluralPipe } from '../../shared/text';
import { MemberDialog } from './member.dialog';
import { ResetPasswordDialog } from './reset-password.dialog';

const PAGE_SIZE = 25;
const ACTIVE: readonly (boolean | null)[] = [true, false, null];

@Component({
  selector: 'app-members-page',
  imports: [AgoPipe, FormsModule, RouterLink, FullDatePipe, PluralPipe, TuiAvatar, TuiButton, TuiChip, TuiDataList, TuiDropdown, TuiHeader, TuiInput, TuiLoader, TuiPagination, TuiSegmented, TuiTitle],
  templateUrl: './members.page.html',
  styleUrl: './admin.scss',
})
export class MembersPage {
  private readonly api = inject(MembersApi);
  private readonly dialogs = inject(TuiDialogService);
  private readonly notifications = inject(TuiNotificationService);
  protected readonly me = inject(SessionStore).user;

  protected readonly search = signal('');
  private readonly applied = signal('');
  protected readonly activeIndex = signal(0);
  protected readonly page = linkedSignal({ source: () => [this.applied(), this.activeIndex()], computation: () => 0 });
  protected readonly menuFor = signal<string | null>(null);

  protected readonly list = resource({
    params: () => ({ search: this.applied(), active: ACTIVE[this.activeIndex()], page: this.page() }),
    loader: ({ params }) => this.api.list(params.search, params.active, params.page + 1, PAGE_SIZE),
  });

  protected pages(total: number): number {
    return Math.ceil(total / PAGE_SIZE);
  }

  constructor() {
    effect((onCleanup) => {
      const value = this.search().trim();
      const timer = setTimeout(() => this.applied.set(value), 300);
      onCleanup(() => clearTimeout(timer));
    });
  }

  protected initials(user: User): string {
    return `${user.lastName.charAt(0)}${user.firstName.charAt(0)}`.toUpperCase();
  }

  protected edit(user: User | null): void {
    this.menuFor.set(null);
    this.dialogs.open<boolean>(new PolymorpheusComponent(MemberDialog), { label: user ? 'Участник' : 'Новый участник', size: 'm', data: user }).subscribe((saved) => {
      if (saved) {
        this.notifications.open(user ? 'Сведения сохранены' : 'Участник добавлен', { appearance: 'positive' }).subscribe();
        this.list.reload();
      }
    });
  }

  protected resetPassword(user: User): void {
    this.menuFor.set(null);
    this.dialogs.open<boolean>(new PolymorpheusComponent(ResetPasswordDialog), { label: 'Новый пароль', size: 's', data: user }).subscribe((done) => {
      if (done) this.notifications.open(`Пароль для ${user.login} изменён`, { appearance: 'positive' }).subscribe();
    });
  }

  protected async toggle(user: User): Promise<void> {
    this.menuFor.set(null);
    try {
      await this.api.setActive(user.id, !user.isActive);
      this.notifications.open(user.isActive ? `${user.login} отключён: войти больше не сможет` : `${user.login} снова может входить`, { appearance: 'positive' }).subscribe();
      this.list.reload();
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative' }).subscribe();
    }
  }
}
