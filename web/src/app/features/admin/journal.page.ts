import { DatePipe } from '@angular/common';
import { Component, computed, effect, inject, input, linkedSignal, resource, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TuiDay, TuiDayRange } from '@taiga-ui/cdk';
import { TuiButton, TuiDropdown, TuiFilterByInputPipe, TuiIcon, TuiInput, TuiLoader, TuiTitle } from '@taiga-ui/core';
import { TuiAvatar, TuiButtonLoading, TuiCalendarRange, TuiChevron, TuiComboBox, TuiDataListWrapper, TuiInputDateRange, TuiSegmented } from '@taiga-ui/kit';
import { TuiHeader } from '@taiga-ui/layout';
import { JournalApi, JournalFilter, MembersApi } from '../../core/api/api';
import { JournalEntry, JournalType } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';
import { PluralPipe } from '../../shared/text';

interface Category {
  readonly key: string;
  readonly label: string;
  readonly icon: string;
  readonly types: readonly JournalType[];
}

/** Виды действий, понятные администратору; у каждого - свой значок и цвет в ленте. */
const CATEGORIES: readonly Category[] = [
  { key: 'auth', label: 'Входы', icon: '@tui.log-in', types: ['Login', 'Logout', 'LoginFailed'] },
  { key: 'projects', label: 'Проекты', icon: '@tui.folder-pen', types: ['ProjectCreated', 'ProjectChanged', 'ProjectDeleted'] },
  { key: 'note', label: 'Записка', icon: '@tui.file-pen', types: ['NoteChanged', 'CheckRun'] },
  { key: 'files', label: 'Файлы', icon: '@tui.file-up', types: ['FileUploaded', 'FileChanged', 'FileDeleted'] },
  { key: 'downloads', label: 'Скачивания', icon: '@tui.download', types: ['Downloaded'] },
  { key: 'members', label: 'Участники', icon: '@tui.user-cog', types: ['UserCreated', 'UserChanged', 'UserStatusChanged'] },
  { key: 'formats', label: 'Форматы', icon: '@tui.file-code', types: ['FormatChanged'] },
];

const CATEGORY_OF = new Map(CATEGORIES.flatMap((category) => category.types.map((type) => [type, category] as const)));

const PERIODS = ['Сегодня', '7 дней', '30 дней', 'Всё время'] as const;
const PAGE_SIZE = 100;

interface Day {
  readonly key: string;
  readonly label: string;
  readonly entries: readonly JournalEntry[];
}

/** Журнал действий пользователей: лента по дням с фильтрами и выгрузкой в Excel. */
@Component({
  selector: 'app-journal-page',
  imports: [
    DatePipe,
    FormsModule,
    PluralPipe,
    TuiAvatar,
    TuiButton,
    TuiButtonLoading,
    TuiCalendarRange,
    TuiChevron,
    TuiComboBox,
    TuiDataListWrapper,
    TuiDropdown,
    TuiFilterByInputPipe,
    TuiHeader,
    TuiIcon,
    TuiInput,
    TuiInputDateRange,
    TuiLoader,
    TuiSegmented,
    TuiTitle,
  ],
  templateUrl: './journal.page.html',
  styleUrls: ['./admin.scss', './journal.page.scss'],
})
export class JournalPage {
  private readonly api = inject(JournalApi);
  private readonly members = inject(MembersApi);

  /** ?user=<id> - открыть журнал сразу по одному участнику (ссылка со страницы «Участники»). */
  readonly user = input<string | undefined>();

  protected readonly categories = CATEGORIES;
  protected readonly periods = PERIODS;

  protected readonly search = signal('');
  private readonly applied = signal('');
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly userId = linkedSignal<string | null>(() => this.user() ?? null);
  protected readonly period = signal(1);
  protected readonly range = signal<TuiDayRange | null>(null);

  protected readonly entries = signal<readonly JournalEntry[]>([]);
  protected readonly total = signal(0);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  private page = 1;
  private request = 0;

  /** Все участники (включая отключённых) - для выбора в фильтре и подписи выбранного. */
  private readonly people = resource({ loader: () => this.members.list('', null, 1, 200).then((page) => page.items) });
  protected readonly peopleIds = computed(() => (this.people.value() ?? []).map((person) => person.id));
  protected readonly personName = computed(() => {
    const names = new Map((this.people.value() ?? []).map((person) => [person.id, `${person.fullName} (${person.login})`]));
    return (id: string) => names.get(id) ?? 'Участник';
  });

  protected readonly filter = computed<JournalFilter>(() => {
    const types = CATEGORIES.filter((category) => this.selected().has(category.key)).flatMap((category) => category.types);
    return { search: this.applied(), userId: this.userId(), types, ...this.bounds() };
  });

  protected readonly days = computed<readonly Day[]>(() => {
    const groups = new Map<string, JournalEntry[]>();
    for (const entry of this.entries()) {
      const key = new Date(entry.occurredAt).toDateString();
      const list = groups.get(key) ?? [];
      list.push(entry);
      groups.set(key, list);
    }
    return [...groups].map(([key, entries]) => ({ key, label: dayLabel(new Date(entries[0].occurredAt)), entries }));
  });

  protected readonly filtered = computed(() => !!this.applied() || !!this.userId() || this.selected().size > 0 || this.period() !== 1);

  constructor() {
    effect((onCleanup) => {
      const value = this.search().trim();
      const timer = setTimeout(() => this.applied.set(value), 300);
      onCleanup(() => clearTimeout(timer));
    });

    // Любое изменение фильтра - лента заново с первой страницы.
    effect(() => {
      this.filter();
      untracked(() => void this.load(true));
    });
  }

  protected exportUrl(): string {
    return this.api.exportUrl(this.filter());
  }

  protected category(entry: JournalEntry): Category {
    return CATEGORY_OF.get(entry.type) ?? CATEGORIES[0];
  }

  protected toggle(key: string): void {
    this.selected.update((set) => {
      const next = new Set(set);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });
  }

  protected setPeriod(index: number): void {
    this.range.set(null);
    this.period.set(index);
  }

  protected setRange(range: TuiDayRange | null): void {
    this.range.set(range);
    this.period.set(range ? -1 : 1);
  }

  protected reset(): void {
    this.search.set('');
    this.applied.set('');
    this.selected.set(new Set());
    this.userId.set(null);
    this.setPeriod(1);
  }

  protected initials(name: string): string {
    const words = name.split(/\s+/).filter(Boolean);
    return ((words[0]?.charAt(0) ?? '') + (words[1]?.charAt(0) ?? '')).toUpperCase() || '?';
  }

  protected async load(reset: boolean): Promise<void> {
    const request = ++this.request;
    if (reset) this.page = 1;
    this.loading.set(true);
    this.error.set(null);

    try {
      const result = await this.api.list(this.filter(), this.page, PAGE_SIZE);
      if (request !== this.request) return;
      this.entries.update((current) => (reset ? result.items : [...current, ...result.items]));
      this.total.set(result.total);
      this.page++;
    } catch (error) {
      if (request === this.request) this.error.set(toProblem(error).message);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  private bounds(): Pick<JournalFilter, 'from' | 'to'> {
    const range = this.range();
    if (range) {
      return { from: range.from.toLocalNativeDate(), to: range.to.append({ day: 1 }).toLocalNativeDate() };
    }

    const today = TuiDay.currentLocal();
    switch (this.period()) {
      case 0:
        return { from: today.toLocalNativeDate(), to: null };
      case 1:
        return { from: today.append({ day: -6 }).toLocalNativeDate(), to: null };
      case 2:
        return { from: today.append({ day: -29 }).toLocalNativeDate(), to: null };
      default:
        return { from: null, to: null };
    }
  }
}

function dayLabel(date: Date): string {
  const today = new Date();
  const yesterday = new Date(today.getFullYear(), today.getMonth(), today.getDate() - 1);
  if (date.toDateString() === today.toDateString()) return 'Сегодня';
  if (date.toDateString() === yesterday.toDateString()) return 'Вчера';
  return date.toLocaleDateString('ru-RU', { day: 'numeric', month: 'long', year: date.getFullYear() === today.getFullYear() ? undefined : 'numeric', weekday: 'long' });
}
