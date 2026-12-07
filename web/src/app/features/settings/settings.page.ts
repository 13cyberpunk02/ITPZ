import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TuiIcon, TuiNotificationService, TuiRadio, TuiTitle } from '@taiga-ui/core';
import { TuiSwitch } from '@taiga-ui/kit';
import { TuiHeader } from '@taiga-ui/layout';
import { NoteView, UserSettings } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';
import { SessionStore } from '../../core/auth/session.store';

interface ViewOption {
  readonly value: NoteView;
  readonly label: string;
  readonly text: string;
  readonly fits: string;
}

/** Личные настройки работы с запиской. Применяются сразу, кнопки «Сохранить» нет. */
@Component({
  selector: 'app-settings-page',
  imports: [FormsModule, TuiHeader, TuiIcon, TuiRadio, TuiSwitch, TuiTitle],
  templateUrl: './settings.page.html',
  styleUrl: './settings.page.scss',
})
export class SettingsPage {
  private readonly session = inject(SessionStore);
  private readonly notifications = inject(TuiNotificationService);

  protected readonly settings = this.session.settings;

  protected readonly views: readonly ViewOption[] = [
    {
      value: 'Document',
      label: 'Документ',
      text: 'Вся записка одной страницей. Вложенные разделы раскрываются на месте, новое добавляется тут же, оглавление показывает, где вы.',
      fits: 'Подходит большинству: всё видно сразу, ничего не нужно запоминать.',
    },
    {
      value: 'Steps',
      label: 'Пошагово',
      text: 'Разделы записки идут шагами с кнопками «Назад» и «Далее». На каждом шаге - только его поля и прогресс заполнения.',
      fits: 'Подходит, если записку заполняете впервые или редко.',
    },
    {
      value: 'Sections',
      label: 'По разделам',
      text: 'Открыт один раздел; вложенные открываются переходом, путь виден в строке навигации.',
      fits: 'Подходит для очень больших записок и тем, кто привык к этому виду.',
    },
  ];

  protected async change(changes: Partial<UserSettings>): Promise<void> {
    try {
      await this.session.updateSettings(changes);
      this.notifications.open('Настройки сохранены', { appearance: 'positive' }).subscribe();
    } catch (error) {
      this.notifications.open(toProblem(error).message, { appearance: 'negative', label: 'Не сохранено' }).subscribe();
    }
  }
}
