import { computed, Injectable, signal } from '@angular/core';

/** То, что сервис знает о каждом открытом редакторе раздела. */
export interface EditorHandle {
  readonly path: () => string | null;
  readonly dirty: () => boolean;
  save(): Promise<boolean>;
  revert(): void;
}

/** Куда перейти после загрузки раздела: прокрутить к нему и, если указано, к полю с ошибкой. */
export interface NoteTarget {
  readonly section: string;
  readonly focus: string | null;
  /** Поставить курсор в первое поле (только что добавленный раздел). */
  readonly edit?: boolean;
}

/**
 * Общее состояние вкладки «Записка» для всех открытых редакторов разделов: какие вложенные разделы
 * раскрыты, куда прокрутить, идёт ли сохранение. Один экземпляр на вкладку (providers в NotePage).
 */
@Injectable()
export class NoteSession {
  /** Явно раскрытые и свёрнутые пользователем разделы; остальные - по глубине. */
  private readonly toggled = signal<ReadonlyMap<string, boolean>>(new Map());
  private readonly editors = signal<ReadonlySet<EditorHandle>>(new Set());

  /** Раздел, к которому нужно прокрутить, когда он загрузится. */
  readonly target = signal<NoteTarget | null>(null);

  readonly pending = signal(0);
  readonly savedAt = signal<Date | null>(null);
  readonly failed = signal(false);

  readonly dirty = computed(() => [...this.editors()].some((editor) => editor.dirty()));

  /** До какой глубины вложенные разделы раскрыты сразу: 1 - разделы записки, 2 - их записи (документы и т. п.). */
  private static readonly OpenDepth = 2;

  isOpen(path: string, depth: number): boolean {
    return this.toggled().get(path) ?? depth <= NoteSession.OpenDepth;
  }

  toggle(path: string, depth: number): void {
    const open = !this.isOpen(path, depth);
    this.toggled.update((map) => new Map(map).set(path, open));
  }

  /** Раскрыть раздел и всех его предков - чтобы он оказался на странице. */
  reveal(path: string): void {
    const steps = path.split('/').filter(Boolean);
    this.toggled.update((map) => {
      const next = new Map(map);
      for (let i = 1; i <= steps.length; i++) next.set('/' + steps.slice(0, i).join('/'), true);
      return next;
    });
  }

  go(section: string, focus: string | null = null, edit = false): void {
    this.reveal(section);
    this.target.set({ section, focus, edit });
  }

  register(editor: EditorHandle): () => void {
    this.editors.update((set) => new Set(set).add(editor));
    return () =>
      this.editors.update((set) => {
        const next = new Set(set);
        next.delete(editor);
        return next;
      });
  }

  /** Сохранить все разделы с несохранёнными правками. */
  async saveAll(): Promise<boolean> {
    const results = await Promise.all([...this.editors()].filter((editor) => editor.dirty()).map((editor) => editor.save()));
    return results.every(Boolean);
  }

  revertAll(): void {
    for (const editor of this.editors()) if (editor.dirty()) editor.revert();
  }

  /** Отметка о сохранении для индикатора «Сохранено». */
  async track<T>(work: Promise<T>, ok: (result: T) => boolean = () => true): Promise<T> {
    this.pending.update((count) => count + 1);
    try {
      const result = await work.catch((error: unknown) => {
        this.failed.set(true);
        throw error;
      });
      if (ok(result)) {
        this.savedAt.set(new Date());
        this.failed.set(false);
      } else {
        this.failed.set(true);
      }
      return result;
    } finally {
      this.pending.update((count) => count - 1);
    }
  }
}
