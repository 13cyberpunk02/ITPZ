import { Component, computed, input, linkedSignal, model, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TuiDay } from '@taiga-ui/cdk';
import { TuiButton, TuiCalendar, TuiDropdown, TuiFilterByInputPipe, TuiIcon, TuiInput } from '@taiga-ui/core';
import { TuiChevron, TuiComboBox, TuiDataListWrapper, TuiInputDate, TuiSelect, TuiTextarea } from '@taiga-ui/kit';
import { FieldDef } from './section-model';
import { checkValue, hintFor } from './value-rules';

const BOOLEAN_OPTIONS = ['true', 'false'];
const SHORT_LIST = 12;

function toDay(value: string): TuiDay | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
  return match ? new TuiDay(Number(match[1]), Number(match[2]) - 1, Number(match[3])) : null;
}

function fromDay(day: TuiDay | null): string {
  if (!day) return '';
  const pad = (n: number): string => String(n).padStart(2, '0');
  return `${day.year}-${pad(day.month + 1)}-${pad(day.day)}`;
}

/** Поле записки: вид ввода выбирается по типу значения из схемы. */
@Component({
  selector: 'app-note-field',
  imports: [
    FormsModule,
    TuiButton,
    TuiChevron,
    TuiComboBox,
    TuiDataListWrapper,
    TuiDropdown,
    TuiFilterByInputPipe,
    TuiCalendar,
    TuiIcon,
    TuiInput,
    TuiInputDate,
    TuiSelect,
    TuiTextarea,
  ],
  templateUrl: './note-field.html',
  styleUrl: './note-field.scss',
  host: { '[attr.data-field]': 'field().key' },
})
export class NoteField {
  readonly field = input.required<FieldDef>();
  readonly values = model.required<readonly string[]>();
  readonly readonly = input(false);
  /** Показать ошибки сразу (после попытки сохранения), а не только после ухода с поля. */
  readonly showErrors = input(false);
  /** Ошибки последней проверки по номеру значения. */
  readonly serverErrors = input<readonly (string | null)[]>([]);
  /** Подпись уже показана снаружи (элемент списка «Подзаголовок», «Текст») - над полем её не повторять. */
  readonly hideLabel = input(false);

  protected readonly touched = signal<readonly boolean[]>([]);

  /** Ошибка проверки скрывается, как только значение изменили. */
  protected readonly server = linkedSignal(() => this.serverErrors());

  protected readonly kind = computed(() => {
    const { type, fixed } = this.field();
    if (fixed !== null) return 'fixed';
    if (type.baseType === 'boolean') return 'boolean';
    if (type.enumeration.length > 0) return type.enumeration.length <= SHORT_LIST ? 'select' : 'combo';
    if (type.baseType === 'date') return 'date';
    if (type.baseType === 'string' && (type.maxLength === null || type.maxLength > 120) && type.length === null) return 'text';
    return 'input';
  });

  protected readonly multiple = computed(() => this.field().max !== 1);
  protected readonly canAdd = computed(() => {
    const max = this.field().max;
    return max === null || this.values().length < max;
  });

  protected readonly hint = computed(() => hintFor(this.field().type));
  protected readonly inputMode = computed(() => {
    const base = this.field().type.baseType;
    return ['decimal', 'double', 'float'].includes(base) ? 'decimal' : ['integer', 'int', 'long', 'short', 'gYear', 'nonNegativeInteger', 'positiveInteger'].includes(base) ? 'numeric' : 'text';
  });

  protected readonly options = computed(() => (this.kind() === 'boolean' ? BOOLEAN_OPTIONS : this.field().type.enumeration.map((option) => option.value)));

  protected readonly stringify = computed(() => {
    if (this.kind() === 'boolean') {
      return (value: string | null): string => (value === 'true' || value === '1' ? 'Да' : value === 'false' || value === '0' ? 'Нет' : '');
    }

    const labels = new Map(this.field().type.enumeration.map((option) => [option.value, option.annotation ? `${option.value} - ${option.annotation}` : option.value]));
    return (value: string | null): string => (value === null ? '' : (labels.get(value) ?? value));
  });

  protected readonly errors = computed(() => {
    const field = this.field();
    const values = this.values();
    const server = this.server();

    return values.map((value, index) => {
      const shown = this.showErrors() || this.touched()[index];
      if (server[index]) return server[index];
      if (!shown) return null;
      if (value.trim() === '') return field.required && index === 0 ? 'Заполните поле' : null;
      const problem = checkValue(value, field.type);
      return problem ? problem.charAt(0).toUpperCase() + problem.slice(1) : null;
    });
  });

  protected id(index: number): string {
    return `f-${this.field().key.replace(/[^\w-]/g, '_')}-${index}`;
  }

  protected set(index: number, value: string | null): void {
    // Повторное то же значение (элементы ввода сообщают его и при записи извне) - не изменение.
    if ((this.values()[index] ?? '') === (value ?? '')) return;
    this.values.update((values) => values.map((current, i) => (i === index ? (value ?? '') : current)));
    this.server.update((errors) => errors.map((error, i) => (i === index ? null : error)));
  }

  protected setDay(index: number, day: TuiDay | null): void {
    this.set(index, fromDay(day));
  }

  /**
   * Даты для полей ввода. Объект даты должен быть один и тот же, пока не изменилось значение:
   * новый объект при каждой проверке шаблона ngModel принимает за новое значение и записывает его в поле,
   * поле обновляется, и проверка повторяется бесконечно - вкладка зависает.
   */
  protected readonly days = computed(() => this.values().map(toDay), {
    equal: (a, b) => a.length === b.length && a.every((day, i) => day === b[i] || (!!day && !!b[i] && day.daySame(b[i]!))),
  });

  protected blur(index: number): void {
    this.touched.update((touched) => {
      const next = [...touched];
      next[index] = true;
      return next;
    });
  }

  protected add(): void {
    this.values.update((values) => [...values, '']);
  }

  protected remove(index: number): void {
    this.values.update((values) => (values.length > 1 ? values.filter((_, i) => i !== index) : ['']));
    this.server.update((errors) => errors.filter((_, i) => i !== index));
  }
}
