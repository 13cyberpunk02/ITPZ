import { Component, computed, inject, resource } from '@angular/core';
import { TuiDialogContext, TuiIcon, TuiLoader } from '@taiga-ui/core';
import { TuiBadge } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { NoteApi, SchemaApi } from '../../../core/api/api';
import { ChildElement, ContentNode, Particle, SchemaElement } from '../../../core/api/models';
import { PluralPipe } from '../../../shared/text';
import { ROOT_LABEL, sectionCaption, sectionHues } from './section-model';

export interface NoteSummaryData {
  readonly workspaceId: string;
  readonly formatId: number;
}

/** Куда перейти: раздел и место в нём (как у кнопки «К следующему незаполненному»). */
export interface NoteSummaryTarget {
  readonly section: string;
  readonly focus: string | null;
}

type State = 'done' | 'errors' | 'empty' | 'missing' | 'optional';

interface Row {
  readonly label: string;
  /** Чем заполнен раздел: наименование организации, ФИО, число документов. */
  readonly detail: string | null;
  readonly state: State;
  readonly problems: number;
  readonly required: boolean;
  readonly hue: number | null;
  readonly target: NoteSummaryTarget;
}

const STATE_TEXT: Record<State, string> = {
  done: 'Заполнено',
  errors: 'Есть ошибки',
  empty: 'Не заполнено',
  missing: 'Не добавлено',
  optional: 'Не добавлено',
};

/**
 * Сводка записки: все разделы верхнего уровня по порядку схемы - что заполнено, что нет и сколько ошибок.
 * Нажатие на строку закрывает сводку и открывает раздел (или место, куда его добавить).
 */
@Component({
  selector: 'app-note-summary-dialog',
  imports: [PluralPipe, TuiBadge, TuiIcon, TuiLoader],
  template: `
    <tui-loader [loading]="data.isLoading()" class="body">
      @if (data.error()) {
        <p class="error" role="alert">Не удалось загрузить записку. Закройте окно и попробуйте ещё раз.</p>
      } @else if (rows().length > 0) {
        <div class="progress">
          <div class="progress__text">
            Заполнено <b>{{ done() }}</b> из <b>{{ required() }}</b> обязательных разделов
            @if (problems() > 0) {
              <span class="progress__errors">· {{ problems() | plural: 'ошибка' : 'ошибки' : 'ошибок' }}</span>
            }
          </div>
          <div class="progress__bar" role="progressbar" [attr.aria-valuenow]="done()" aria-valuemin="0" [attr.aria-valuemax]="required()">
            <span [style.width.%]="required() ? (done() / required()) * 100 : 100"></span>
          </div>
        </div>

        <ul class="rows">
          @for (row of rows(); track row.label) {
            <li>
              <button type="button" class="row" [class.row_tinted]="row.hue !== null" [style.--hue]="row.hue" (click)="open(row)">
                <tui-icon class="row__icon" [class]="'row__icon_' + row.state" [icon]="icon(row.state)" />
                <span class="row__text">
                  <span class="row__label">{{ row.label }}</span>
                  @if (row.detail) {
                    <span class="row__detail">{{ row.detail }}</span>
                  }
                </span>
                <span class="row__state" [class]="'row__state_' + row.state">
                  {{ stateText(row.state) }}
                  @if (row.required && (row.state === 'missing' || row.state === 'empty')) {
                    <small>обязательно</small>
                  }
                </span>
                @if (row.problems > 0) {
                  <span tuiBadge appearance="negative" size="s">{{ row.problems }}</span>
                }
                <tui-icon icon="@tui.chevron-right" class="row__go" />
              </button>
            </li>
          }
        </ul>
      }
    </tui-loader>
  `,
  styleUrl: './note-summary.dialog.scss',
})
export class NoteSummaryDialog {
  private readonly context = injectContext<TuiDialogContext<NoteSummaryTarget | undefined, NoteSummaryData>>();
  private readonly note = inject(NoteApi);
  private readonly schemas = inject(SchemaApi);

  protected readonly data = resource({
    params: () => this.context.data,
    loader: async ({ params }) => {
      const [node, schema] = await Promise.all([this.note.section(params.workspaceId, null), this.schemas.element(params.formatId, null)]);
      return { node, schema };
    },
  });

  protected readonly rows = computed<readonly Row[]>(() => (this.data.hasValue() ? summarize(this.data.value().node, this.data.value().schema) : []));
  protected readonly required = computed(() => this.rows().filter((row) => row.required).length);
  protected readonly done = computed(() => this.rows().filter((row) => row.required && row.state === 'done').length);
  protected readonly problems = computed(() => this.rows().reduce((sum, row) => sum + row.problems, 0));

  protected stateText(state: State): string {
    return STATE_TEXT[state];
  }

  protected icon(state: State): string {
    return state === 'done' ? '@tui.circle-check' : state === 'errors' ? '@tui.circle-alert' : state === 'optional' ? '@tui.circle-dashed' : '@tui.circle';
  }

  protected open(row: Row): void {
    this.context.completeWith(row.target);
  }
}

/** Строки сводки: «Общие сведения» (поля самой записки) и каждый раздел верхнего уровня по порядку схемы. */
function summarize(node: ContentNode, schema: SchemaElement): Row[] {
  const hues = sectionHues(schema);
  const sections: { element: ChildElement; required: boolean; alternatives: readonly ChildElement[] }[] = [];
  const sectionLabels = new Set<string>();

  // Разделы по порядку схемы. Из вариантов выбора («линейный объект» или «производственный») - добавленный,
  // а если не добавлен ни один - одна строка на весь выбор.
  const walk = (particle: Particle | null | undefined, optional: boolean): void => {
    if (!particle) return;
    if (particle.kind === 'element') {
      if (!particle.element.isComplex) return;
      sections.push({ element: particle.element, required: !optional && particle.element.minOccurs > 0, alternatives: [] });
      sectionLabels.add(particle.element.label);
      return;
    }
    const groupOptional = optional || particle.minOccurs === 0;
    if (particle.kind === 'choice') {
      const options = particle.items.flatMap((item) => (item.kind === 'element' && item.element.isComplex ? [item.element] : []));
      if (options.length === particle.items.length && options.length > 1) {
        options.forEach((option) => sectionLabels.add(option.label));
        const present = options.filter((option) => node.items.some((item) => item.name === option.name));
        if (present.length > 0) present.forEach((element) => sections.push({ element, required: !groupOptional, alternatives: [] }));
        else sections.push({ element: options[0], required: !groupOptional, alternatives: options });
        return;
      }
      particle.items.forEach((item) => walk(item, true));
      return;
    }
    particle.items.forEach((item) => walk(item, groupOptional));
  };
  walk(schema.complex?.content, false);

  const root = node.path;
  const mentions = (message: string, label: string): boolean => message.includes(`«${label}»`);

  // Поля самой записки: ошибки корня, кроме «не добавлен раздел …» (они - в строках разделов).
  const ownProblems = node.problems.filter((problem) => problem.path === root && ![...sectionLabels].some((label) => mentions(problem.message, label))).length;
  const ownFields = node.items.filter((item) => !item.isSection);
  const ownFilled = ownFields.some((item) => item.filled);
  const rows: Row[] = [
    {
      label: ROOT_LABEL,
      detail: null,
      state: ownProblems > 0 ? (ownFilled ? 'errors' : 'empty') : 'done',
      problems: ownProblems,
      required: true,
      hue: null,
      target: { section: root, focus: null },
    },
  ];

  for (const { element, required, alternatives } of sections) {
    const entries = node.items.filter((item) => item.isSection && item.name === element.name);
    const hue = hues.get(element.name) ?? null;

    if (entries.length === 0) {
      const label = alternatives.length > 0 ? alternatives.map((option) => option.label).join(' или ') : element.label;
      const missing = node.problems.find((problem) => problem.path === root && (alternatives.length > 0 ? alternatives : [element]).some((option) => mentions(problem.message, option.label)));
      rows.push({
        label,
        detail: alternatives.length > 0 ? 'Выберите один из вариантов' : null,
        state: required ? 'missing' : 'optional',
        problems: missing ? 1 : 0,
        required,
        hue,
        // Раздела ещё нет: показать место, где его добавить.
        target: { section: root, focus: missing ? `${missing.path}|${missing.message}` : `${root}|Не заполнено «${element.label}»` },
      });
      continue;
    }

    const problems = entries.reduce((sum, entry) => sum + entry.problemCount, 0);
    const filled = entries.some((entry) => entry.filled);
    const titles = entries.map((entry) => sectionCaption(element, entry).title).filter((title): title is string => !!title);
    const detail = entries.length > 1 ? `${entries.length} шт.${titles[0] ? ` · ${titles[0]}…` : ''}` : (titles[0] ?? null);
    rows.push({
      label: element.label,
      detail,
      state: problems > 0 ? (filled ? 'errors' : 'empty') : filled ? 'done' : 'empty',
      problems,
      required,
      hue,
      target: { section: entries[0].path, focus: null },
    });
  }

  return rows;
}
