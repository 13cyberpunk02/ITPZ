import { Component, computed, effect, inject, resource, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { TuiButton, TuiDialogContext, TuiDropdown, TuiError, TuiIcon, TuiInput, tuiValidationErrorsProvider } from '@taiga-ui/core';
import { TuiButtonLoading, TuiChevron, TuiDataListWrapper, TuiSegmented, TuiSelect, TuiSwitch, TuiTextarea } from '@taiga-ui/kit';
import { injectContext } from '@taiga-ui/polymorpheus';
import { FormatsApi, WorkspacesApi } from '../../core/api/api';
import { Format, PROJECT_TYPES, ProjectType, Workspace } from '../../core/api/models';
import { toProblem } from '../../core/api/problem';
import { inspectNoteFile, NoteFileInfo } from './note-file';

export interface CreateProjectData {
  readonly templateId: string | null;
  /** Сразу открыть загрузку готовой записки из XML. */
  readonly fromFile?: boolean;
}

interface Option<T> {
  readonly value: T;
  readonly label: string;
}

@Component({
  selector: 'app-create-project-dialog',
  imports: [
    ReactiveFormsModule,
    TuiButton,
    TuiButtonLoading,
    TuiChevron,
    TuiDataListWrapper,
    TuiDropdown,
    TuiError,
    TuiIcon,
    TuiInput,
    TuiSegmented,
    TuiSelect,
    TuiSwitch,
    TuiTextarea,
  ],
  providers: [
    tuiValidationErrorsProvider({
      required: 'Заполните поле',
      maxlength: ({ requiredLength }: { requiredLength: number }) => `Не длиннее ${requiredLength} символов`,
      server: (message: string) => message,
    }),
  ],
  templateUrl: './create-project.dialog.html',
  styleUrl: './create-project.dialog.scss',
})
export class CreateProjectDialog {
  private readonly workspaces = inject(WorkspacesApi);
  private readonly formats = inject(FormatsApi);

  protected readonly context = injectContext<TuiDialogContext<Workspace | undefined, CreateProjectData>>();
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  /** 0 - пустая записка по формату, 1 - копия шаблона, 2 - готовая записка из XML-файла. */
  protected readonly source = signal(this.context.data.fromFile ? 2 : this.context.data.templateId ? 1 : 0);

  protected readonly noteFile = signal<File | null>(null);
  protected readonly noteInfo = signal<NoteFileInfo | null>(null);
  protected readonly noteError = signal<string | null>(null);
  protected readonly dragging = signal(false);

  protected async pickNote(file: File | null | undefined): Promise<void> {
    this.dragging.set(false);
    this.noteError.set(null);
    if (!file) return;

    if (!file.name.toLowerCase().endsWith('.xml')) {
      this.noteFile.set(null);
      this.noteInfo.set(null);
      this.noteError.set('Нужен файл .xml');
      return;
    }

    this.noteFile.set(file);
    const info = await inspectNoteFile(file);
    this.noteInfo.set(info);

    // Шифр из записки - если пользователь ещё не ввёл свой.
    if (info.number && !this.form.controls.code.value.trim()) {
      this.form.controls.code.setValue(info.number.slice(0, 100));
    }
  }

  protected dropNote(event: DragEvent): void {
    event.preventDefault();
    void this.pickNote(event.dataTransfer?.files[0]);
  }

  protected readonly typeOptions: readonly Option<ProjectType>[] = Object.entries(PROJECT_TYPES).map(([value, label]) => ({ value: value as ProjectType, label }));

  protected readonly formatList = resource({ loader: () => this.formats.list(true) });
  protected readonly templateList = resource({ loader: () => this.workspaces.list({ scope: 'Templates', pageSize: 100 }) });

  protected readonly formatOptions = computed<readonly Option<number>[]>(() =>
    [...(this.formatList.value() ?? [])]
      .sort((a, b) => b.major - a.major || b.minor - a.minor)
      .map((format: Format, index) => ({ value: format.id, label: `Формат ${format.version}${index === 0 ? ' (актуальный)' : ''}` })),
  );

  protected readonly templateOptions = computed<readonly Option<string>[]>(() =>
    (this.templateList.value()?.items ?? []).map((template) => ({ value: template.id, label: `${template.name} (формат ${template.format.version})` })),
  );

  protected readonly stringify = (option: Option<unknown> | null): string => option?.label ?? '';
  protected readonly matcher = (a: Option<unknown> | null, b: Option<unknown> | null): boolean => a?.value === b?.value;

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(500)] }),
    code: new FormControl('', { nonNullable: true, validators: Validators.maxLength(100) }),
    type: new FormControl<Option<ProjectType> | null>(this.typeOptions[0], Validators.required),
    format: new FormControl<Option<number> | null>(null),
    template: new FormControl<Option<string> | null>(null),
    comment: new FormControl('', { nonNullable: true, validators: Validators.maxLength(2000) }),
    isPublic: new FormControl(false, { nonNullable: true }),
  });

  constructor() {
    // Актуальная версия формата и выбранный шаблон подставляются, как только загрузятся списки.
    effect(() => {
      const [latest] = this.formatOptions();
      if (latest && !untracked(() => this.form.controls.format.value)) {
        this.form.controls.format.setValue(latest);
      }
    });

    effect(() => {
      const wanted = this.context.data.templateId;
      const found = this.templateOptions().find((option) => option.value === wanted);
      if (found && !untracked(() => this.form.controls.template.value)) {
        this.form.controls.template.setValue(found);
      }
    });
  }

  protected async submit(): Promise<void> {
    const fromTemplate = this.source() === 1;
    const fromFile = this.source() === 2;
    const sourceControl = fromTemplate ? this.form.controls.template : this.form.controls.format;

    if (fromFile) {
      if (!this.noteFile()) this.noteError.set('Выберите XML-файл записки');
    } else if (!sourceControl.value) {
      sourceControl.setErrors({ required: true });
    }

    const invalid = (['name', 'code', 'type', 'comment'] as const).some((name) => this.form.controls[name].invalid) || (!fromFile && sourceControl.invalid);
    if (invalid || (fromFile && (!this.noteFile() || this.noteInfo()?.problem))) {
      this.form.markAllAsTouched();
      return;
    }

    this.busy.set(true);
    this.error.set(null);

    try {
      const value = this.form.getRawValue();
      const fields = {
        name: value.name.trim(),
        code: value.code.trim() || null,
        comment: value.comment.trim() || null,
        type: value.type!.value,
        isPublic: value.isPublic,
      };
      const created = fromFile
        ? await this.workspaces.import(this.noteFile()!, fields)
        : await this.workspaces.create({ ...fields, formatId: fromTemplate ? null : value.format!.value, templateId: fromTemplate ? value.template!.value : null });
      this.context.completeWith(created);
    } catch (error) {
      const problem = toProblem(error);
      let shown = false;

      if (problem.fields['note']) {
        this.noteError.set(problem.fields['note'][0]);
        shown = true;
      }

      for (const [field, messages] of Object.entries(problem.fields)) {
        const control = this.form.get(field === 'formatId' ? 'format' : field === 'templateId' ? 'template' : field);
        if (control) {
          control.setErrors({ server: messages[0] });
          control.markAsTouched();
          shown = true;
        }
      }

      if (!shown) {
        this.error.set(problem.message);
      }
    } finally {
      this.busy.set(false);
    }
  }
}
