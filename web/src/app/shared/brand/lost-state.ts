import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { Embers } from './embers';
import { FlameMark } from './flame-mark';

/**
 * «Ничего не нашлось»: страница 404, недоступный проект и подобное. Знак с живым пламенем;
 * при code="404" ноль в коде заменяет знак. Кнопки - содержимым компонента.
 */
@Component({
  selector: 'app-lost-state',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Embers, FlameMark],
  template: `
    <app-embers [count]="12" />
    <div class="glow"></div>
    @if (code(); as value) {
      <p class="code" [attr.aria-label]="'Ошибка ' + value">
        @for (char of value.split(''); track $index) {
          @if (char === '0') {
            <app-flame-mark class="code__mark" [animated]="true" />
          } @else {
            <span>{{ char }}</span>
          }
        }
      </p>
    } @else {
      <app-flame-mark class="mark" [animated]="true" />
    }
    <h1>{{ heading() }}</h1>
    @if (text()) {
      <p class="text">{{ text() }}</p>
    }
    <div class="actions"><ng-content /></div>
  `,
  styles: `
    :host {
      position: relative;
      display: grid;
      justify-items: center;
      gap: 0.75rem;
      padding: clamp(3rem, 10vh, 6rem) 1rem;
      overflow: hidden;
      text-align: center;
      isolation: isolate;
      --ember: #f5c518;
      --ember-core: #ffe680;
    }

    app-embers {
      z-index: -1;
    }

    .glow {
      position: absolute;
      top: 8%;
      left: 50%;
      z-index: -1;
      width: min(36rem, 90%);
      aspect-ratio: 1;
      border-radius: 50%;
      background: radial-gradient(circle, rgb(255 244 131 / 45%) 0%, rgb(255 244 131 / 0%) 65%);
      transform: translateX(-50%);
    }

    .code {
      display: flex;
      align-items: center;
      gap: 0.75rem;
      margin: 0;
      color: var(--tui-text-primary);
      font-weight: 800;
      font-size: clamp(5rem, 14vw, 8.5rem);
      line-height: 1;
      letter-spacing: -0.02em;

      &__mark {
        width: 0.86em;
      }
    }

    .mark {
      width: 7rem;
    }

    h1 {
      margin: 1rem 0 0;
      font: var(--tui-typography-heading-h4);
    }

    .text {
      max-width: 30rem;
      margin: 0;
      color: var(--tui-text-secondary);
      font: var(--tui-typography-body-l);
    }

    .actions {
      display: flex;
      flex-wrap: wrap;
      justify-content: center;
      gap: 0.75rem;
      margin-top: 1rem;

      &:empty {
        display: none;
      }
    }

    @media (prefers-reduced-motion: no-preference) {
      .code, .mark, h1, .text, .actions {
        animation: appear 0.6s cubic-bezier(0.2, 0.8, 0.2, 1) both;
      }

      h1 { animation-delay: 0.1s; }
      .text { animation-delay: 0.18s; }
      .actions { animation-delay: 0.26s; }

      .glow {
        animation: breathe 4s ease-in-out infinite;
      }
    }

    @keyframes appear {
      from { opacity: 0; transform: translateY(0.75rem); }
    }

    @keyframes breathe {
      50% { opacity: 0.6; transform: translateX(-50%) scale(1.08); }
    }
  `,
})
export class LostState {
  readonly heading = input.required<string>();
  readonly text = input<string>();
  readonly code = input<string>();
}
