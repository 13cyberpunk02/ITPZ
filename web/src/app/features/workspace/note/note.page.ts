import { Component, inject, input, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { NoteOutline } from './note-outline';
import { SectionEditor } from './section-editor';

/** Вкладка «Записка»: оглавление слева, форма раздела справа. Открытый раздел - в адресе (?section=…). */
@Component({
  selector: 'app-note-page',
  imports: [NoteOutline, SectionEditor],
  template: `
    <div class="layout">
      <aside class="outline">
        <app-note-outline [current]="section() ?? null" (open)="go($event)" />
      </aside>
      <section class="editor">
        <app-section-editor [path]="section() ?? null" [focus]="focus() ?? null" (open)="go($event)" />
      </section>
    </div>
  `,
  styles: `
    .layout {
      display: grid;
      grid-template-columns: minmax(15rem, 20rem) minmax(0, 1fr);
      gap: 1.5rem;
      align-items: start;
    }

    .outline {
      position: sticky;
      top: 0;
      max-height: calc(100vh - 12rem);
      overflow: auto;
      padding: 0.5rem;
      border-radius: var(--tui-radius-l);
      background: var(--tui-background-base);
      box-shadow: var(--tui-shadow-small);
    }

    .editor {
      min-width: 0;
      padding: 1.5rem;
      border-radius: var(--tui-radius-l);
      background: var(--tui-background-base);
      box-shadow: var(--tui-shadow-small);
    }

    @media (max-width: 60rem) {
      .layout {
        grid-template-columns: 1fr;
      }

      .outline {
        position: static;
        max-height: 16rem;
      }
    }
  `,
})
export class NotePage {
  private readonly router = inject(Router);
  private readonly editor = viewChild.required(SectionEditor);

  /** Из адреса страницы. */
  readonly section = input<string>();
  /** Место ошибки, к которому нужно прокрутить (переход со вкладки «Проверка»). */
  readonly focus = input<string>();

  protected go(path: string | null): void {
    void this.router.navigate([], { queryParams: { section: path, focus: null }, queryParamsHandling: 'merge' });
  }

  /** Для перехода с других вкладок: сохранить несохранённое. */
  flush(): Promise<boolean> {
    return this.editor().flush();
  }
}
