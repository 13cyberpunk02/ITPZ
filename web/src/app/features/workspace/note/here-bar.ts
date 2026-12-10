import { Component, DestroyRef, ElementRef, inject, signal } from '@angular/core';
import { TuiIcon } from '@taiga-ui/core';
import { ROOT_LABEL } from './section-model';

interface Place {
  readonly label: string;
  readonly element: HTMLElement;
}

/**
 * Строка «Вы здесь» над формой вида «Документ»: цепочка разделов, в которых находится то, что сейчас
 * вверху экрана, - «Сведения о застройщике › Юридическое лицо › Адрес». Цвет - раздела верхнего уровня.
 * Нажатие на звено прокручивает к этому разделу.
 */
@Component({
  selector: 'app-here-bar',
  imports: [TuiIcon],
  template: `
    <nav class="here" [class.here_tinted]="hue() !== null" [style.--hue]="hue()" aria-label="Вы здесь">
      <tui-icon icon="@tui.map-pin" class="here__icon" />
      @if (places().length === 0) {
        <span class="here__part here__part_last">{{ rootLabel }}</span>
      }
      @for (place of places(); track $index; let last = $last) {
        <button type="button" class="here__part" [class.here__part_last]="last" [attr.title]="place.label" (click)="scrollTo(place)">{{ place.label }}</button>
        @if (!last) {
          <tui-icon icon="@tui.chevron-right" class="here__sep" />
        }
      }
    </nav>
  `,
  styleUrl: './here-bar.scss',
})
export class HereBar {
  private readonly host = inject(ElementRef<HTMLElement>);
  protected readonly rootLabel = ROOT_LABEL;
  protected readonly places = signal<readonly Place[]>([]);
  protected readonly hue = signal<string | null>(null);
  private frame = 0;

  constructor() {
    // Прокручивается не всегда окно, а и область содержимого: слушаем прокрутку любого элемента.
    const onScroll = (): void => {
      if (this.frame) return;
      this.frame = requestAnimationFrame(() => {
        this.frame = 0;
        this.locate();
      });
    };
    document.addEventListener('scroll', onScroll, { capture: true, passive: true });
    const timer = setInterval(() => this.locate(), 1500);
    inject(DestroyRef).onDestroy(() => {
      document.removeEventListener('scroll', onScroll, { capture: true });
      clearInterval(timer);
      cancelAnimationFrame(this.frame);
    });
  }

  protected scrollTo(place: Place): void {
    place.element.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  /** Что сейчас под строкой: идём от элемента в этой точке вверх и собираем разделы и карточки. */
  private locate(): void {
    const bar = (this.host.nativeElement as HTMLElement).querySelector('.here');
    const editor = (this.host.nativeElement as HTMLElement).parentElement;
    if (!bar || !editor) return;

    const box = editor.getBoundingClientRect();
    const y = bar.getBoundingClientRect().bottom + 16;
    const places: Place[] = [];
    let hue: string | null = null;

    for (let node = document.elementFromPoint(box.left + box.width / 2, y) as HTMLElement | null; node && node !== editor; node = node.parentElement) {
      let label: string | null | undefined = null;
      if (node.matches('section.group')) {
        label = node.querySelector(':scope > .group__head h3')?.textContent;
        hue = node.style.getPropertyValue('--hue') || hue;
      } else if (node.matches('article.card')) {
        label = node.querySelector(':scope > .card__head .card__title')?.textContent;
      } else if (node.matches('.entry-item')) {
        const head = node.querySelector(':scope > .entry-item__head');
        label = [head?.querySelector('.entry-item__label')?.textContent, head?.querySelector('.entry-item__title')?.textContent].filter(Boolean).join(': ');
      }
      const text = label?.replace(/\s+/g, ' ').trim();
      if (text) places.unshift({ label: text, element: node });
    }

    const same = places.length === this.places().length && places.every((place, i) => place.element === this.places()[i].element && place.label === this.places()[i].label);
    if (!same) this.places.set(places);
    this.hue.set(hue);
  }
}
