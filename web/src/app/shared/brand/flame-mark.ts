import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * Знак института: кольцо и пламя эмблемы, нарисованные в разметке - так пламя можно оживить.
 * Размер задаётся шириной элемента; animated - пламя колышется и светится.
 */
@Component({
  selector: 'app-flame-mark',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.animated]': 'animated()', 'aria-hidden': 'true' },
  template: `
    <svg viewBox="0 0 1932 1932">
      <circle class="disc" cx="966" cy="966" r="915" />
      <circle class="ring" cx="966" cy="966" r="915" />
      <circle class="line" cx="966" cy="966" r="964" />
      <circle class="line" cx="966" cy="966" r="866" />
      <g class="flame">
        <path
          transform="translate(966 966) scale(1.1) translate(-979 -675)"
          d="M873 82C1120 190 1500 420 1500 840C1500 1060 1390 1190 1262 1265C1230 1280 1205 1235 1235 1210C1330 1150 1372 1040 1370 950C1365 780 1200 500 938 385C960 480 880 560 810 598C640 680 560 820 575 920C590 1060 660 1200 750 1222C778 1230 780 1268 745 1268C600 1260 470 1060 458 830C450 600 560 480 660 410C780 330 850 200 873 82Z"
        />
      </g>
    </svg>
  `,
  styles: `
    :host {
      display: inline-block;
      width: 3rem;
      aspect-ratio: 1;
    }

    svg {
      display: block;
      width: 100%;
      height: 100%;
      overflow: visible;
    }

    .disc {
      fill: #fff;
    }

    .ring {
      fill: none;
      stroke: #fff483;
      stroke-width: 96;
    }

    .line {
      fill: none;
      stroke: #1e1e1e;
      stroke-width: 14;
    }

    .flame path {
      fill: #fff483;
      stroke: #1e1e1e;
      stroke-width: 20;
      stroke-linejoin: round;
    }

    .flame {
      transform-box: fill-box;
      transform-origin: 50% 100%;
    }

    @media (prefers-reduced-motion: no-preference) {
      :host(.animated) .flame {
        animation: flicker 2.6s ease-in-out infinite;
      }

      :host(.animated) svg {
        animation: glow 3.2s ease-in-out infinite;
      }
    }

    // Пламя колышется неровно, как настоящее: несколько опорных точек с разным наклоном и высотой.
    @keyframes flicker {
      0%, 100% { transform: scale(1, 1) skewX(0deg); }
      20% { transform: scale(0.99, 1.035) skewX(-1.6deg); }
      45% { transform: scale(1.01, 0.985) skewX(1deg); }
      70% { transform: scale(0.995, 1.025) skewX(-0.6deg); }
      85% { transform: scale(1.005, 0.995) skewX(1.4deg); }
    }

    @keyframes glow {
      0%, 100% { filter: drop-shadow(0 0 0.5rem rgb(255 214 64 / 35%)); }
      50% { filter: drop-shadow(0 0 1.25rem rgb(255 214 64 / 60%)); }
    }
  `,
})
export class FlameMark {
  readonly animated = input(false);
}
