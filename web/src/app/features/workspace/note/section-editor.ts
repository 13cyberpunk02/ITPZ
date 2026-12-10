import { NgTemplateOutlet } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, DestroyRef, ElementRef, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TuiButton, TuiDialogService, TuiIcon, TuiLoader, TuiNotificationService, TuiRadio, TuiTitle } from '@taiga-ui/core';
import { TUI_CONFIRM, TuiBadge, TuiButtonLoading, TuiConfirmData } from '@taiga-ui/kit';
import { TuiHeader } from '@taiga-ui/layout';
import { firstValueFrom } from 'rxjs';
import { NoteApi, SchemaApi } from '../../../core/api/api';
import { ChildElement, ContentNode, ProjectFile, SchemaElement } from '../../../core/api/models';
import { toProblem } from '../../../core/api/problem';
import { PluralPipe } from '../../../shared/text';
import { PickFileData, PickFileDialog } from '../files/pick-file.dialog';
import { WorkspaceStore } from '../workspace.store';
import { PolymorpheusComponent } from '@taiga-ui/polymorpheus';
import { SessionStore } from '../../../core/auth/session.store';
import { NoteField } from './note-field';
import { NoteSession } from './note-session';
import {
  Block,
  buildBlocks,
  carryOver,
  findChild,
  initialState,
  ListEntry,
  ListOption,
  nodeFilled,
  problemTarget,
  sectionHues,
  topSection,
  ROOT_LABEL,
  sameState,
  sectionCaption,
  readableTitle,
  SectionEntry,
  SectionState,
  toChanges,
  visible,
} from './section-model';

interface Loaded {
  readonly node: ContentNode;
  readonly schema: SchemaElement;
  readonly blocks: readonly Block[];
}

interface Crumb {
  readonly path: string;
  readonly label: string;
  /** Наименование раздела по его содержимому: «Градостроительный план № РФ-02». */
  readonly title?: string | null;
}

/** Шаг вида «Пошагово»: блоки корневого раздела, которые на нём показаны. */
export interface NoteStep {
  readonly label: string;
  readonly blocks: readonly Block[];
  /** Имя вложенного раздела верхнего уровня (для шага-раздела) - по нему находится шаг ошибки. */
  readonly name: string | null;
  /** Оттенок раздела: тот же цвет, что в оглавлении и в виде «Документ». */
  readonly hue: number | null;
  readonly problems: number;
}

/**
 * Форма одного раздела записки. Изменения полей сохраняются сами (автосохранение) или кнопкой и Ctrl+S,
 * изменения состава - сразу. expand - вложенные разделы раскрываются карточками на месте (вид «Документ»),
 * иначе открываются переходом; nested - редактор внутри карточки родителя (без своего заголовка).
 */
@Component({
  selector: 'app-section-editor',
  imports: [FormsModule, NgTemplateOutlet, NoteField, PluralPipe, TuiBadge, TuiButton, TuiButtonLoading, TuiHeader, TuiIcon, TuiLoader, TuiRadio, TuiTitle],
  templateUrl: './section-editor.html',
  styleUrl: './section-editor.scss',
  host: {
    '(document:keydown)': 'shortcut($event)',
    // Цвет раздела верхнего уровня: вложенные редакторы получают его от родителя.
    '[style.--hue]': 'nested() ? null : hue()',
    '[class.tinted]': '!nested() && hue() !== null',
  },
})
export class SectionEditor {
  private readonly note = inject(NoteApi);
  private readonly schemas = inject(SchemaApi);
  private readonly store = inject(WorkspaceStore);
  private readonly dialogs = inject(TuiDialogService);
  private readonly notifications = inject(TuiNotificationService);
  private readonly host = inject(ElementRef);
  private uidCounter = 0;
  protected readonly session = inject(NoteSession);
  private readonly user = inject(SessionStore);
  private readonly autoSave = computed(() => this.user.settings().autoSave);

  readonly path = input<string | null>(null);
  /** Адрес ошибки: после загрузки раздела к ней прокручивается форма. */
  readonly focus = input<string | null>(null);
  /** Вложенные разделы - карточками на месте, а не переходом. */
  readonly expand = input(false);
  /** Редактор внутри карточки родителя: без заголовка и навигации. */
  readonly nested = input(false);
  /** Глубина вложенности (0 - корень): до какой глубины карточки раскрыты сразу. */
  readonly depth = input(0);
  /** Вид «Пошагово»: показывать только блоки этого шага. */
  readonly step = input<number | null>(null);
  readonly open = output<string | null>();
  /** Раздел сохранён: родитель обновляет подпись карточки. */
  readonly saved = output<ContentNode>();

  protected readonly loaded = signal<Loaded | null>(null);
  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly conflict = signal(false);
  protected readonly showErrors = signal(false);
  protected readonly crumbs = signal<readonly Crumb[]>([]);
  /** Оттенки разделов верхнего уровня (по порядку в схеме). */
  protected readonly hues = signal<ReadonlyMap<string, number>>(new Map());
  /** Открыт корень записки: у каждого раздела свой цвет. Иначе - цвет раздела верхнего уровня, в котором находимся. */
  protected readonly atRoot = computed(() => topSection(this.loaded()?.node.path) === null);
  protected readonly hue = computed(() => {
    const top = topSection(this.loaded()?.node.path);
    return top === null ? null : (this.hues().get(top) ?? null);
  });

  private readonly initial = signal<SectionState | null>(null);
  protected readonly state = signal<SectionState | null>(null);

  protected readonly canEdit = computed(() => this.store.canEdit() && (this.loaded()?.node.canEdit ?? false));
  protected readonly dirty = computed(() => {
    const state = this.state();
    const initial = this.initial();
    return !!state && !!initial && !sameState(state, initial);
  });

  /** «Крошки» с наименованиями из текущего раздела: после сохранения подписи обновляются сразу. */
  protected readonly trail = computed<readonly Crumb[]>(() => {
    const names = this.loaded()?.node.trail ?? [];
    return this.crumbs().map((crumb, i) => (i === 0 ? crumb : { ...crumb, title: readableTitle(names[i - 1] ?? null) }));
  });

  /** Заголовок: наименование раздела, а над ним - чем раздел является («Документ №2»). */
  protected readonly title = computed(() => {
    const loaded = this.loaded();
    if (!loaded) return { main: '', kind: null };
    const last = this.trail().at(-1);
    const label = last?.label ?? loaded.schema.label;
    return last?.title ? { main: last.title, kind: label } : { main: label, kind: null };
  });

  /** Ошибки проверки: по полям и общие для раздела. */
  protected readonly problems = computed(() => {
    const loaded = this.loaded();
    const byField = new Map<string, (string | null)[]>();
    const general: string[] = [];
    /** Куда прокручивать для каждой ошибки: ключ «адрес|текст» → селектор места в форме. */
    const places = new Map<string, string>();
    if (!loaded) return { byField, byGroup: new Map<string, string>(), byEntry: new Map<string, string>(), general, places };

    const labels = new Map<string, string>();
    const groups = new Map<string, string>();
    const choices: { key: string; labels: string[] }[] = [];
    const listNames = new Set<string>();
    const byEntry = new Map<string, string>();
    const collect = (blocks: readonly Block[]): void => {
      for (const block of blocks) {
        if (block.kind === 'field') labels.set(`Не заполнено «${block.field.label}»`, block.field.key);
        if (block.kind === 'sections') groups.set(block.element.label, block.element.name);
        if (block.kind === 'list') {
          choices.push({ key: block.key, labels: block.options.map((option) => option.element.label) });
          block.options.forEach((option) => listNames.add(option.element.name));
        }
        if (block.kind === 'choice') {
          choices.push({ key: block.key, labels: block.options.map((option) => option.label) });
          block.options.forEach((option) => collect(option.blocks));
        }
      }
    };
    collect(loaded.blocks);
    const fieldKeys = new Set(labels.values());
    for (const block of loaded.blocks) if (block.kind === 'field') fieldKeys.add(block.field.key);
    const byGroup = new Map<string, string>();
    const field = (key: string): string => `app-note-field[data-field="${CSS.escape(key)}"]`;
    const group = (key: string): string => `[data-group="${CSS.escape(key)}"]`;

    for (const problem of loaded.node.problems) {
      const target = problemTarget(loaded.node.path, problem.path) ?? (problem.path === loaded.node.path && labels.has(problem.message) ? { key: labels.get(problem.message)!, index: 0 } : null);

      const place = `${problem.path}|${problem.message}`;

      if (target && listNames.has(target.key)) {
        byEntry.set(`${target.key}[${target.index}]`, stripLabel(problem.message));
        places.set(place, `[data-entry^="${CSS.escape(target.key)}:"]`);
      } else if (target && fieldKeys.has(target.key)) {
        const list = byField.get(target.key) ?? [];
        list[target.index] = target.key === labels.get(problem.message) ? 'Заполните поле' : stripLabel(problem.message);
        byField.set(target.key, list);
        places.set(place, field(target.key));
      } else if (problem.path === loaded.node.path && groupProblem(problem.message, groups)) {
        const [name, text] = groupProblem(problem.message, groups)!;
        byGroup.set(name, text);
        places.set(place, group(name));
      } else if (problem.path === loaded.node.path && problem.message.startsWith('Нужно заполнить одно из:')) {
        const choice = choices.find((candidate) => candidate.labels.some((label) => problem.message.includes(`«${label}»`)));
        if (choice) {
          const list = loaded.blocks.some((block) => block.kind === 'list' && block.key === choice.key);
          byGroup.set(choice.key, list ? 'Добавьте хотя бы один из вариантов' : 'Выберите один из вариантов');
          places.set(place, group(choice.key));
        } else {
          general.push(problem.message);
        }
      } else {
        general.push(problem.message);
      }
    }

    return { byField, byGroup, byEntry, general, places };
  });

  /** Файловый раздел (имя файла + контрольная сумма): эти поля заполняются по загруженному файлу. */
  protected readonly fileSection = computed(() => {
    const loaded = this.loaded();
    if (!loaded || !findChild(loaded.schema, 'FileName') || !findChild(loaded.schema, 'FileChecksum')) return null;
    const value = (key: string): string => (this.state()?.values[key]?.[0] ?? '').trim();
    const format = findChild(loaded.schema, 'FileFormat');
    return {
      name: value('FileName'),
      format: value('FileFormat'),
      folder: value('FileRelativePath'),
      checksum: value('FileChecksum'),
      signatures: this.entries('SignFile').map((entry) => entry.title ?? ''),
      formats: format?.value?.enumeration.map((option) => option.value) ?? [],
    };
  });

  /** Основное содержимое и служебные атрибуты (необязательные id, ссылки, оформление - в свёрнутом блоке «Дополнительно»). */
  protected readonly parts = computed(() => {
    const fileFields = this.fileSection() ? FILE_FIELDS : new Set<string>();
    const blocks = (this.loaded()?.blocks ?? []).filter((block) => !(block.kind === 'field' && fileFields.has(block.field.key)) && !(block.kind === 'sections' && fileFields.has(block.element.name)));
    const extra = blocks.filter(
      (block) => block.kind === 'field' && block.field.key.startsWith('@') && !block.field.required && SERVICE_ATTRIBUTES.has(block.field.key.slice(1)),
    );
    return { main: blocks.filter((block) => !extra.includes(block)), extra };
  });

  /** Шаги вида «Пошагово»: общие сведения (поля корня), затем каждый вложенный раздел верхнего уровня. */
  readonly steps = computed<readonly NoteStep[]>(() => {
    const { main, extra } = this.parts();
    const problems = this.problems();
    // Выбор, в котором каждый вариант - раздел (вид объекта: линейный, производственный, непроизводственный),
    // - отдельный шаг: это самая большая часть записки, ей не место внутри общих сведений.
    const sectionChoice = (block: Block): block is Extract<Block, { kind: 'choice' }> =>
      block.kind === 'choice' && block.options.length > 0 && block.options.every((option) => option.blocks.length > 0 && option.blocks.every((inner) => inner.kind === 'sections'));
    const fields = main.filter((block) => block.kind !== 'sections' && !sectionChoice(block));
    const groupNames = new Set(main.filter((block) => block.kind === 'sections').map((block) => block.element.name));
    for (const block of main) if (sectionChoice(block)) groupNames.add(block.key);
    const fieldProblems =
      [...problems.byField.values()].reduce((sum, list) => sum + list.filter(Boolean).length, 0) +
      [...problems.byGroup.keys()].filter((key) => !groupNames.has(key)).length +
      problems.general.length;
    const steps: NoteStep[] = [{ label: ROOT_LABEL, blocks: [...fields, ...extra], name: null, problems: fieldProblems, hue: null }];

    for (const block of main) {
      if (sectionChoice(block)) {
        const option = block.options[this.selected(block.key)];
        const names = option ? option.blocks.flatMap((inner) => (inner.kind === 'sections' ? [inner.element.name] : [])) : [];
        const count = names.reduce((sum, name) => sum + this.entries(name).reduce((inner, entry) => inner + entry.problemCount, 0), 0) + (problems.byGroup.has(block.key) ? 1 : 0);
        steps.push({ label: option?.label ?? 'Выберите вариант', blocks: [block], name: names[0] ?? null, problems: count, hue: names[0] ? (this.hues().get(names[0]) ?? null) : null });
        continue;
      }
      if (block.kind !== 'sections') continue;
      const entries = this.entries(block.element.name);
      const count = entries.reduce((sum, entry) => sum + entry.problemCount, 0) + (problems.byGroup.has(block.element.name) ? 1 : 0);
      steps.push({ label: block.element.label, blocks: [block], name: block.element.name, problems: count, hue: this.hues().get(block.element.name) ?? null });
    }

    return steps;
  });

  /** Что показать: весь раздел или блоки текущего шага. */
  protected readonly shown = computed(() => {
    const step = this.step();
    const parts = this.parts();
    if (step === null) return parts;
    return { main: this.steps()[step]?.blocks ?? [], extra: [] };
  });

  protected readonly attaching = signal(false);

  /** Выбрать файл проекта для раздела: имя, формат, папка, CRC32 и подписи заполнит сервер. */
  protected async attach(): Promise<void> {
    const workspaceId = this.store.id();
    const info = this.fileSection();
    if (!workspaceId || !info || !(await this.flush())) return;

    const file = await firstValueFrom(
      this.dialogs.open<ProjectFile | undefined>(new PolymorpheusComponent(PickFileDialog), {
        label: info.name ? 'Заменить файл' : 'Выбрать файл',
        size: 'm',
        data: { workspaceId, current: info.name ? { name: info.name, folder: info.folder } : null, formats: info.formats } satisfies PickFileData,
      }),
      { defaultValue: undefined },
    );

    const loaded = this.loaded();
    if (!file || !loaded) return;

    this.attaching.set(true);
    try {
      const node = await this.note.attachFile(workspaceId, loaded.node.path, loaded.node.fingerprint, file.id);
      this.apply(node, loaded.schema);
      this.store.noteChanged();
      this.notifications.open(`Файл «${file.name}» указан в разделе`, { appearance: 'positive' }).subscribe();
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.status === 409) this.conflict.set(true);
      else this.notifications.open(toProblem(error).message, { appearance: 'negative', label: 'Файл не привязан' }).subscribe();
    } finally {
      this.attaching.set(false);
    }
  }

  protected readonly extraOpen = signal(false);

  /** Заполнено ли что-то в дополнительных полях - тогда блок раскрыт. */
  protected readonly extraFilled = computed(() => this.parts().extra.some((block) => block.kind === 'field' && this.values(block.field.key).some((value) => value.trim() !== '')));

  private requested: string | null | undefined;

  constructor() {
    effect(() => {
      const path = this.path();
      const formatId = this.store.formatId();
      if (formatId !== null) {
        untracked(() => void this.show(path, formatId));
      }
    });

    effect(() => {
      const focus = this.focus();
      const node = untracked(() => this.loaded()?.node);
      if (focus && node && untracked(() => this.path()) === this.requested) this.reveal(focus);
    });

    // Автосохранение: через секунду тишины после последней правки. Пока идёт сохранение - ждём его.
    effect((onCleanup) => {
      this.state();
      if (!this.autoSave() || this.saving() || !this.dirty() || !this.canEdit() || this.conflict()) return;
      const timer = setTimeout(() => void this.save({ quiet: true }), 1000);
      onCleanup(() => clearTimeout(timer));
    });

    // Переход к разделу (оглавление, добавление, ошибка проверки): когда раздел загружен - прокрутить к нему.
    effect(() => {
      const target = this.session.target();
      const node = this.loaded()?.node;
      if (!target || !node || target.section !== node.path) return;
      untracked(() => {
        this.session.target.set(null);
        if (target.focus) {
          this.reveal(target.focus);
          return;
        }
        setTimeout(() => {
          const host = this.host.nativeElement as HTMLElement;
          scrollTo(host.closest<HTMLElement>('[data-path]') ?? host, 'start');
          // Курсор - в первое поле нового раздела, если человек сам ещё не перешёл в какое-то поле (иначе, например,
          // открытый календарь даты закрылся бы).
          const active = document.activeElement;
          const typing = active instanceof HTMLInputElement || active instanceof HTMLTextAreaElement || active instanceof HTMLSelectElement || (active as HTMLElement | null)?.isContentEditable;
          if (target.edit && !typing) host.querySelector<HTMLElement>('input:not([type=radio]):not([type=checkbox]), textarea')?.focus({ preventScroll: true });
        }, 80);
      });
    });

    const destroyRef = inject(DestroyRef);
    destroyRef.onDestroy(
      this.session.register({ path: () => this.loaded()?.node.path ?? null, dirty: () => this.dirty(), save: () => this.save(), revert: () => this.revert() }),
    );

    const beforeUnload = (event: BeforeUnloadEvent): void => {
      if (this.dirty()) event.preventDefault();
    };
    window.addEventListener('beforeunload', beforeUnload);
    destroyRef.onDestroy(() => window.removeEventListener('beforeunload', beforeUnload));
  }

  /** Сохранить несохранённое (перед переходом в другой раздел). */
  async flush(): Promise<boolean> {
    return this.dirty() ? this.save() : true;
  }

  private async show(path: string | null, formatId: number): Promise<void> {
    const workspaceId = this.store.id();
    if (!workspaceId || this.requested === path) return;

    // Несохранённые правки предыдущего раздела не теряются при переходе.
    if (this.dirty()) await this.save();

    this.requested = path;
    this.loading.set(true);
    this.loadError.set(null);
    this.conflict.set(false);
    this.showErrors.set(false);

    try {
      const node = await this.note.section(workspaceId, path);
      const schema = await this.schemas.element(formatId, node.path);
      if (this.requested !== path) return;

      this.apply(node, schema);
      if (!this.nested()) {
        void this.buildCrumbs(formatId, node.path);
        const root = '/' + node.path.split('/').filter(Boolean)[0];
        void this.schemas.element(formatId, root).then((rootSchema) => this.hues.set(sectionHues(rootSchema)), () => undefined);
      }
      this.reveal(untracked(() => this.focus()));
    } catch (error) {
      if (this.requested !== path) return;
      const problem = toProblem(error);
      this.loaded.set(null);
      this.loadError.set(problem.status === 404 ? 'Раздел не найден: возможно, его удалили. Откройте раздел из оглавления.' : problem.message);
    } finally {
      if (this.requested === path) this.loading.set(false);
    }
  }

  /** Прокрутить к полю с ошибкой (или к первой ошибке раздела) и поставить в него курсор. */
  private reveal(focus: string | null): void {
    if (!focus) return;
    this.showErrors.set(true);
    // Место - «путь|сообщение» (кнопка «К следующему незаполненному») или только путь (вкладка «Проверка»).
    const places = this.problems().places;
    const selector = places.get(focus) ?? [...places].find(([key]) => key.startsWith(`${focus}|`))?.[1];

    setTimeout(() => {
      const host = this.host.nativeElement as HTMLElement;
      // Раздел мог загрузиться до этой проверки и не знать о ней: тогда поле или вложенный раздел ищем
      // по названию из сообщения («Не заполнено «Шифр пояснительной записки»»), только у самого раздела.
      const quoted = /«(.+)»\s*$/.exec(focus.split('|').slice(1).join('|'))?.[1];
      const text = (element: Element | null | undefined): string => (element?.textContent ?? '').replace(/\s+/g, ' ').replace(/\s*\*\s*$/, '').trim();
      const own = (element: HTMLElement): boolean => element.parentElement?.closest('app-section-editor') === host;
      const byLabel = quoted
        ? [...host.querySelectorAll<HTMLElement>('app-note-field')].find((field) => own(field) && text(field.querySelector('.label')) === quoted) ??
          [...host.querySelectorAll<HTMLElement>('[data-group]')].find((group) => own(group) && text(group.querySelector('h3')) === quoted)
        : undefined;
      const element =
        (selector && host.querySelector<HTMLElement>(selector)) || byLabel || host.querySelector<HTMLElement>('.notice_negative, .group_invalid, .choice_invalid');
      // Ошибка не у поля (например, «файл не загружен»): показать сам раздел.
      if (!element) {
        scrollTo(host.closest<HTMLElement>('[data-path]') ?? host, 'start');
        return;
      }
      if (element.closest('details') && !(element.closest('details') as HTMLDetailsElement).open) (element.closest('details') as HTMLDetailsElement).open = true;
      scrollTo(element, 'center');
      element.querySelector<HTMLElement>('input, textarea')?.focus({ preventScroll: true });
    }, 50);
  }

  /** previous - состояние, которое сохранялось: выбранный вариант и пустые абзацы остаются на экране. */
  private apply(node: ContentNode, schema: SchemaElement, previous?: SectionState): void {
    const blocks = buildBlocks(schema);
    const state = previous ? carryOver(initialState(blocks, node), previous) : initialState(blocks, node);
    this.loaded.set({ node, schema, blocks });
    this.initial.set(state);
    this.state.set(state);
  }

  private async buildCrumbs(formatId: number, path: string): Promise<void> {
    const steps = path.split('/').filter(Boolean);
    const crumbs: Crumb[] = [];

    for (let i = 0; i < steps.length; i++) {
      const current = '/' + steps.slice(0, i + 1).join('/');
      if (i === 0) {
        crumbs.push({ path: current, label: ROOT_LABEL });
        continue;
      }
      const parent = await this.schemas.element(formatId, '/' + steps.slice(0, i).join('/'));
      const name = steps[i].replace(/\[\d+\]$/, '');
      crumbs.push({ path: current, label: sectionCaption(findChild(parent, name), { name, path: current, title: null }).label });
    }

    if (this.loaded()?.node.path === path) this.crumbs.set(crumbs);
  }

  protected child(name: string): ChildElement | null {
    const loaded = this.loaded();
    return loaded ? findChild(loaded.schema, name) : null;
  }

  protected values(key: string): readonly string[] {
    return this.state()?.values[key] ?? [''];
  }

  protected setValues(key: string, values: readonly string[]): void {
    this.state.update((state) => (state ? { ...state, values: { ...state.values, [key]: values } } : state));
  }

  protected entries(name: string): readonly SectionEntry[] {
    return this.state()?.sections[name] ?? [];
  }

  protected caption(element: ChildElement, entry: SectionEntry): { label: string; title: string | null } {
    return sectionCaption(element, { name: entry.name, path: entry.keep ?? '', title: entry.title });
  }

  /**
   * Раздел, который встречается не больше одного раза («Лица, подписавшие документацию», «Главный инженер»,
   * «Адрес в пределах РФ»), показывается полями прямо на месте - без карточки и перехода: меньше уровней,
   * по которым надо прокликиваться. Списки остаются карточками. В «По разделам» на корне записки разделы
   * по-прежнему открываются переходом - иначе корень превратился бы во всю записку.
   */
  protected inline(element: ChildElement): boolean {
    return element.maxOccurs === 1 && (this.expand() || !this.atRoot());
  }

  protected canAdd(element: ChildElement): boolean {
    return element.maxOccurs === null || this.entries(element.name).length < element.maxOccurs;
  }

  protected canRemove(element: ChildElement): boolean {
    return this.entries(element.name).length > element.minOccurs || element.minOccurs === 0;
  }

  protected selected(key: string): number {
    return this.state()?.choices[key] ?? -1;
  }

  protected listEntries(key: string): readonly ListEntry[] {
    return this.state()?.lists[key] ?? [];
  }

  protected optionOf(block: Extract<Block, { kind: 'list' }>, name: string): ListOption {
    return block.options.find((option) => option.element.name === name)!;
  }

  private updateList(key: string, change: (entries: readonly ListEntry[]) => readonly ListEntry[]): void {
    this.state.update((state) => (state ? { ...state, lists: { ...state.lists, [key]: change(state.lists[key] ?? []) } } : state));
  }

  protected setListValue(key: string, entry: ListEntry, value: string): void {
    this.updateList(key, (entries) => entries.map((candidate) => (candidate.uid === entry.uid ? { ...candidate, value } : candidate)));
  }

  /** Добавить элемент повторяемого выбора: абзац - пустым полем тут же, раздел - сохраняется и раскрывается. */
  protected async addToList(block: Extract<Block, { kind: 'list' }>, option: ListOption): Promise<void> {
    const uid = `${option.element.name}:new:${++this.uidCounter}`;
    const entry: ListEntry = { uid, name: option.element.name, value: option.field ? '' : null, keep: null, title: null, problemCount: 0 };
    this.updateList(block.key, (entries) => [...entries, entry]);

    if (option.field) {
      setTimeout(() => (this.host.nativeElement as HTMLElement).querySelector<HTMLElement>(`[data-entry="${CSS.escape(uid)}"] textarea, [data-entry="${CSS.escape(uid)}"] input`)?.focus());
      return;
    }

    if (await this.save({ quiet: true })) {
      const created = this.listEntries(block.key).find((candidate) => candidate.uid === uid);
      if (!created?.keep) return;
      if (this.expand()) this.session.go(created.keep, null, true);
      else this.open.emit(created.keep);
    }
  }

  protected moveInList(key: string, index: number, delta: number): void {
    this.updateList(key, (entries) => {
      const target = index + delta;
      if (target < 0 || target >= entries.length) return entries;
      const next = [...entries];
      [next[index], next[target]] = [next[target], next[index]];
      return next;
    });
  }

  protected async removeFromList(block: Extract<Block, { kind: 'list' }>, entry: ListEntry): Promise<void> {
    const label = this.optionOf(block, entry.name).element.label;
    const filled = entry.keep !== null || (entry.value ?? '').trim() !== '';
    if (filled && !(await this.confirm(`Удалить «${label}»?`, entry.keep ? 'Раздел и всё, что в нём заполнено, будут удалены.' : 'Текст будет удалён.', 'Удалить'))) return;

    this.updateList(block.key, (entries) => entries.filter((candidate) => candidate.uid !== entry.uid));
    if (entry.keep) await this.save();
  }

  /** Вложенный раздел из списка сохранён: обновить подпись. */
  protected retitleEntry(key: string, keep: string, node: ContentNode): void {
    const title = node.trail.at(-1) ?? null;
    const update = (state: SectionState | null): SectionState | null =>
      state ? { ...state, lists: { ...state.lists, [key]: (state.lists[key] ?? []).map((entry) => (entry.keep === keep ? { ...entry, title } : entry)) } } : state;
    this.initial.update(update);
    this.state.update(update);
  }

  /** Ошибки проверки у абзаца списка: по имени элемента и его номеру среди одноимённых. */
  protected entryErrors(key: string, entry: ListEntry): readonly string[] {
    const entries = this.listEntries(key);
    const index = entries.filter((candidate) => candidate.name === entry.name).indexOf(entry);
    const message = this.problems().byEntry.get(`${entry.name}[${index}]`);
    return message ? [message] : [];
  }

  /** Добавить вложенный раздел: сохраняется сразу и открывается для заполнения (в виде «Документ» - тут же, карточкой). */
  /** Переход из вложенного редактора (в виде «По разделам» - к созданной записи) поднимается до страницы. */
  protected forward(path: string | null): void {
    this.open.emit(path);
  }

  protected async add(element: ChildElement): Promise<void> {
    const before = this.entries(element.name).length;
    this.state.update((state) =>
      state ? { ...state, sections: { ...state.sections, [element.name]: [...(state.sections[element.name] ?? []), { name: element.name, keep: null, title: null, problemCount: 0 }] } } : state,
    );

    if (await this.save({ quiet: true })) {
      const created = this.entries(element.name)[before];
      if (!created?.keep) return;
      if (this.expand() || this.inline(element)) this.session.go(created.keep, null, true);
      else this.open.emit(created.keep);
    }
  }

  /** Вложенный раздел сохранён: обновить подпись его карточки, не трогая несохранённое в этом разделе. */
  protected retitle(name: string, keep: string, node: ContentNode): void {
    const title = node.trail.at(-1) ?? null;
    const update = (state: SectionState | null): SectionState | null =>
      state ? { ...state, sections: { ...state.sections, [name]: (state.sections[name] ?? []).map((entry) => (entry.keep === keep ? { ...entry, title, filled: nodeFilled(node) } : entry)) } } : state;
    this.initial.update(update);
    this.state.update(update);
  }

  protected async remove(element: ChildElement, entry: SectionEntry): Promise<void> {
    const caption = this.caption(element, entry);
    const confirmed = await this.confirm(
      `Удалить «${caption.label}»?`,
      caption.title ? `Раздел «${caption.title}» и всё, что в нём заполнено, будут удалены.` : 'Раздел и всё, что в нём заполнено, будут удалены.',
      'Удалить',
    );
    if (!confirmed) return;

    this.state.update((state) =>
      state ? { ...state, sections: { ...state.sections, [element.name]: (state.sections[element.name] ?? []).filter((candidate) => candidate !== entry) } } : state,
    );
    await this.save();
  }

  /** Сменить вариант: данные прежнего варианта удаляются, поэтому - с подтверждением, если они есть. */
  protected async choose(block: Extract<Block, { kind: 'choice' }>, index: number): Promise<void> {
    const state = this.state();
    const current = this.selected(block.key);
    if (!state || current === index) return;

    const previous = block.options[current];
    if (previous && hasData(previous.blocks, state)) {
      const confirmed = await this.confirm('Сменить вариант?', `Заполненные данные варианта «${previous.label}» будут удалены.`, 'Сменить');
      if (!confirmed) {
        // Вернуть переключатель на прежний вариант.
        this.state.set({ ...state, choices: { ...state.choices, [block.key]: -2 } });
        setTimeout(() => this.state.set(state));
        return;
      }
    }

    this.state.set({ ...state, choices: { ...state.choices, [block.key]: index } });

    // Если в выбранном варианте есть обязательный раздел - он создаётся сразу, чтобы его можно было открыть.
    const option = block.options[index];
    const required = option.blocks.filter((candidate): candidate is Extract<Block, { kind: 'sections' }> => candidate.kind === 'sections' && candidate.element.minOccurs > 0);
    for (const sections of required) {
      if (this.entries(sections.element.name).length === 0) {
        this.state.update((s) =>
          s ? { ...s, sections: { ...s.sections, [sections.element.name]: [{ name: sections.element.name, keep: null, title: null, problemCount: 0 }] } } : s,
        );
      }
    }

    await this.save();
  }

  revert(): void {
    this.state.set(this.initial());
    this.showErrors.set(false);
  }

  protected async reload(): Promise<void> {
    const formatId = this.store.formatId();
    this.requested = undefined;
    this.initial.set(this.state());
    if (formatId !== null) await this.show(this.path(), formatId);
  }

  /** quiet - автосохранение: ошибки заполнения не подсвечиваются, пока человек не нажал «Сохранить». */
  async save(options: { quiet?: boolean } = {}): Promise<boolean> {
    const loaded = this.loaded();
    const state = this.state();
    const workspaceId = this.store.id();
    if (!loaded || !state || !workspaceId || this.saving()) return false;

    this.saving.set(true);

    try {
      const node = await this.session.track(this.note.save(workspaceId, loaded.node.path, toChanges(loaded.blocks, state, loaded.node.fingerprint)));
      if (this.state() === state) {
        this.apply(node, loaded.schema, state);
      } else {
        // Пока шло сохранение, человек продолжил печатать: его новые правки остаются и уйдут следующим сохранением.
        this.loaded.set({ ...loaded, node });
        this.initial.set(carryOver(initialState(loaded.blocks, node), state));
      }
      if (!options.quiet) this.showErrors.set(true);
      this.store.noteChanged();
      this.saved.emit(node);
      return true;
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.status === 409) {
        this.conflict.set(true);
      } else {
        this.notifications.open(toProblem(error).message, { appearance: 'negative', label: 'Не сохранено' }).subscribe();
      }
      return false;
    } finally {
      this.saving.set(false);
    }
  }

  protected shortcut(event: KeyboardEvent): void {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 's') {
      event.preventDefault();
      if (this.dirty()) void this.save();
    }
  }

  protected navigate(path: string | null): void {
    this.open.emit(path);
  }

  private confirm(label: string, content: string, yes: string): Promise<boolean> {
    return firstValueFrom(
      this.dialogs.open<boolean>(TUI_CONFIRM, {
        label,
        size: 's',
        data: { content, yes, no: 'Отмена', appearance: ['primary-destructive', 'secondary'] } satisfies TuiConfirmData,
      }),
      { defaultValue: false },
    );
  }
}

/**
 * Плавно прокрутить к месту. Пока соседние разделы догружаются, страница растёт и место может уехать
 * за край экрана - тогда через полсекунды докрутить ещё раз.
 */
function scrollTo(element: HTMLElement, block: ScrollLogicalPosition): void {
  element.scrollIntoView({ behavior: 'smooth', block });
  setTimeout(() => {
    const rect = element.getBoundingClientRect();
    if (element.isConnected && (rect.bottom <= 0 || rect.top >= window.innerHeight)) element.scrollIntoView({ block });
  }, 600);
}

const FILE_FIELDS = new Set(['FileName', 'FileFormat', 'FileRelativePath', 'FileChecksum', 'SignFile']);

/**
 * Служебные атрибуты схемы: идентификаторы, ссылки между элементами, оформление. Их обычно не заполняют,
 * поэтому необязательные прячутся в «Дополнительно». Остальные необязательные атрибуты (номер НОПРИЗ
 * субподрядчика, гриф, код «Электронного бюджета» и т. п.) - сведения по существу и показываются сразу.
 */
const SERVICE_ATTRIBUTES = new Set(['id', 'ObjectID', 'ObjectIDREFS', 'SchemaLink', 'Unique', 'Title', 'align', 'description', 'KSIcode']);

/** «Шифр …»: значение не соответствует → значение не соответствует (подпись уже видна над полем). */
function stripLabel(message: string): string {
  const match = /^«[^»]+»: (.+)$/.exec(message);
  const text = match ? match[1] : message;
  return text.charAt(0).toUpperCase() + text.slice(1);
}

/** «Не заполнено «Документы»» или «Документы»: нужно не меньше 2 → ошибка группы разделов. */
function groupProblem(message: string, groups: ReadonlyMap<string, string>): [string, string] | null {
  const missing = /^Не заполнено «(.+)»$/.exec(message);
  if (missing && groups.has(missing[1])) return [groups.get(missing[1])!, 'Обязательный раздел: добавьте его'];

  const counted = /^«(.+)»: (.+)$/.exec(message);
  if (counted && groups.has(counted[1])) return [groups.get(counted[1])!, counted[2].charAt(0).toUpperCase() + counted[2].slice(1)];

  return null;
}

function hasData(blocks: readonly Block[], state: SectionState): boolean {
  for (const block of visible(blocks, state.choices)) {
    if (block.kind === 'field' && (state.values[block.field.key] ?? []).some((value) => value.trim() !== '')) return true;
    if (block.kind === 'sections' && (state.sections[block.element.name] ?? []).some((entry) => entry.keep !== null)) return true;
    if (block.kind === 'list' && (state.lists[block.key] ?? []).some((entry) => entry.keep !== null || (entry.value ?? '').trim() !== '')) return true;
  }
  return false;
}
