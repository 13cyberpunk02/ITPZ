import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * Искры, поднимающиеся снизу вверх: фон для страниц с эмблемой. Занимает весь родитель
 * (родителю нужен position: relative), щелчки не перехватывает. Без анимации в системе - не показывается.
 */
@Component({
  selector: 'app-embers',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true' },
  template: `
    @for (spark of sparks(); track $index) {
      <i
        [style.left.%]="spark.left"
        [style.width.px]="spark.size"
        [style.height.px]="spark.size"
        [style.animation-duration.s]="spark.duration"
        [style.animation-delay.s]="spark.delay"
        [style.--drift]="spark.drift + 'px'"
      ></i>
    }
  `,
  styles: `
    :host {
      position: absolute;
      inset: 0;
      overflow: hidden;
      pointer-events: none;
    }

    i {
      position: absolute;
      bottom: -1rem;
      display: none;
      border-radius: 50%;
      background: radial-gradient(circle, var(--ember-core, #fffbe0) 0%, var(--ember, #fff483) 45%, transparent 75%);
      opacity: 0;
    }

    @media (prefers-reduced-motion: no-preference) {
      i {
        display: block;
        animation: rise linear infinite;
      }
    }

    @keyframes rise {
      0% { transform: translate(0, 0) scale(1); opacity: 0; }
      10% { opacity: 0.9; }
      60% { opacity: 0.6; }
      100% { transform: translate(var(--drift), -105vh) scale(0.3); opacity: 0; }
    }
  `,
})
export class Embers {
  readonly count = input(18);

  /** Положение и ход каждой искры: псевдослучайно, но одинаково при каждом показе. */
  protected readonly sparks = computed(() =>
    Array.from({ length: this.count() }, (_, i) => {
      const r = (n: number): number => {
        const x = Math.sin((i + 1) * 12.9898 + n * 78.233) * 43758.5453;
        return x - Math.floor(x);
      };
      return {
        left: Math.round(r(1) * 100),
        size: 4 + Math.round(r(2) * 6),
        duration: 7 + Math.round(r(3) * 70) / 10,
        delay: -Math.round(r(4) * 140) / 10,
        drift: Math.round((r(5) - 0.5) * 160),
      };
    }),
  );
}
