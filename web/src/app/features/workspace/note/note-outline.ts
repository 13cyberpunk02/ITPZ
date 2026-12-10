import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { TuiIcon, TuiLoader } from '@taiga-ui/core';
import { TuiBadge } from '@taiga-ui/kit';
import { NoteApi, SchemaApi } from '../../../core/api/api';
import { WorkspaceStore } from '../workspace.store';
import { findChild, ROOT_LABEL, sectionCaption, sectionHues } from './section-model';

interface OutlineNode {
  readonly path: string;
  readonly label: string;
  readonly title: string | null;
  readonly problems: number;
  readonly hasChildren: boolean;
  /** Оттенок раздела верхнего уровня. */
  readonly hue?: number | null;
}

/** Оглавление записки: дерево разделов с числом ошибок; ветви подгружаются при раскрытии. */
@Component({
  selector: 'app-note-outline',
  imports: [NgTemplateOutlet, TuiBadge, TuiIcon, TuiLoader],
  templateUrl: './note-outline.html',
  styleUrl: './note-outline.scss',
})
export class NoteOutline {
  private readonly note = inject(NoteApi);
  private readonly schemas = inject(SchemaApi);
  protected readonly store = inject(WorkspaceStore);

  /** Открытый раздел. */
  readonly current = input<string | null>(null);
  readonly open = output<string>();

  protected readonly root = signal<OutlineNode | null>(null);
  protected readonly active = computed(() => this.current() ?? this.root()?.path ?? null);
  protected readonly children = signal<ReadonlyMap<string, readonly OutlineNode[]>>(new Map());
  protected readonly expanded = signal<ReadonlySet<string>>(new Set());
  protected readonly loadingPaths = signal<ReadonlySet<string>>(new Set());

  constructor() {
    // Перечитать раскрытые ветви после изменения записки.
    effect(() => {
      this.store.noteVersion();
      const formatId = this.store.formatId();
      if (formatId !== null) untracked(() => void this.refresh(formatId));
    });

    // Раскрыть путь до открытого раздела.
    effect(() => {
      const current = this.current();
      const formatId = this.store.formatId();
      if (formatId === null || !current) return;
      untracked(() => {
        const steps = current.split('/').filter(Boolean);
        for (let i = 1; i < steps.length; i++) this.expand('/' + steps.slice(0, i).join('/'));
      });
    });
  }

  private async refresh(formatId: number): Promise<void> {
    const workspaceId = this.store.id();
    if (!workspaceId) return;

    const rootNode = await this.note.section(workspaceId, null);
    this.root.set({ path: rootNode.path, label: ROOT_LABEL, title: null, problems: 0, hasChildren: true });

    const open = new Set(this.expanded());
    open.add(rootNode.path);
    this.expanded.set(open);

    await Promise.all([...open].map((path) => this.load(path, formatId)));
  }

  private async load(path: string, formatId: number): Promise<void> {
    const workspaceId = this.store.id();
    if (!workspaceId) return;

    this.loadingPaths.update((set) => new Set(set).add(path));

    try {
      const [node, schema] = await Promise.all([this.note.section(workspaceId, path), this.schemas.element(formatId, path)]);
      // У разделов верхнего уровня - свой цвет, тот же, что в форме.
      const hues = path.split('/').filter(Boolean).length === 1 ? sectionHues(schema) : null;
      const items: OutlineNode[] = node.items
        .filter((item) => item.isSection)
        .map((item) => {
          const element = findChild(schema, item.name);
          const caption = sectionCaption(element, item);
          return { path: item.path, label: caption.label, title: caption.title, problems: item.problemCount, hasChildren: true, hue: hues?.get(item.name) ?? null };
        });

      this.children.update((map) => new Map(map).set(path, items));
    } catch {
      // Раздел мог быть удалён - ветвь просто сворачивается.
      this.expanded.update((set) => {
        const next = new Set(set);
        next.delete(path);
        return next;
      });
    } finally {
      this.loadingPaths.update((set) => {
        const next = new Set(set);
        next.delete(path);
        return next;
      });
    }
  }

  protected isOpen(path: string): boolean {
    return this.expanded().has(path);
  }

  protected expand(path: string): void {
    if (this.expanded().has(path)) return;
    this.expanded.update((set) => new Set(set).add(path));
    const formatId = this.store.formatId();
    if (formatId !== null && !this.children().has(path)) void this.load(path, formatId);
  }

  protected toggle(path: string): void {
    if (this.expanded().has(path)) {
      this.expanded.update((set) => {
        const next = new Set(set);
        next.delete(path);
        return next;
      });
    } else {
      this.expand(path);
    }
  }

  protected select(node: OutlineNode): void {
    this.open.emit(node.path);
  }
}
