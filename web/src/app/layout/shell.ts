import { Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { TUI_DARK_MODE, TuiButton, TuiDataList, TuiDialogService, TuiDropdown, TuiTitle } from '@taiga-ui/core';
import { TuiAvatar, TuiChevron } from '@taiga-ui/kit';
import { TuiNavigation } from '@taiga-ui/layout';
import { PolymorpheusComponent } from '@taiga-ui/polymorpheus';
import { SessionStore } from '../core/auth/session.store';
import { ChangePasswordDialog } from './change-password.dialog';

const ASIDE_KEY = 'itpz.aside';

@Component({
  selector: 'app-shell',
  imports: [RouterLink, RouterOutlet, TuiAvatar, TuiButton, TuiChevron, TuiDataList, TuiDropdown, TuiNavigation, TuiTitle],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
})
export class Shell {
  private readonly session = inject(SessionStore);
  private readonly router = inject(Router);
  private readonly dialogs = inject(TuiDialogService);

  protected readonly dark = inject(TUI_DARK_MODE);
  protected readonly user = this.session.user;
  protected readonly isAdmin = this.session.isAdmin;
  protected readonly expanded = signal(localStorage.getItem(ASIDE_KEY) !== 'collapsed');
  protected readonly menuOpen = signal(false);

  protected readonly initials = computed(() => {
    const user = this.user();
    return user ? `${user.lastName.charAt(0)}${user.firstName.charAt(0)}`.toUpperCase() : '';
  });

  protected toggleAside(): void {
    this.expanded.update((value) => !value);
    localStorage.setItem(ASIDE_KEY, this.expanded() ? 'expanded' : 'collapsed');
  }

  protected toggleTheme(): void {
    this.menuOpen.set(false);
    this.dark.set(!this.dark());
  }

  protected changePassword(): void {
    this.menuOpen.set(false);
    this.dialogs.open(new PolymorpheusComponent(ChangePasswordDialog), { label: 'Смена пароля', size: 's' }).subscribe();
  }

  protected async logout(): Promise<void> {
    this.menuOpen.set(false);
    await this.session.logout().catch(() => undefined);
    await this.router.navigate(['/login']);
  }
}
