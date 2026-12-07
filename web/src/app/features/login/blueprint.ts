import { ChangeDetectionStrategy, Component, DestroyRef, afterNextRender, inject, signal } from '@angular/core';

/** Точка привязки курсора на плане: координаты в единицах рисунка и подпись. */
interface Snap {
  readonly x: number;
  readonly y: number;
}

/** Масштаб плана: между осями 1 и 2 - 180 единиц рисунка, это 6000 мм. */
const MM_PER_UNIT = 6000 / 180;

/** Начало координат - пересечение осей 1 и В. */
const ORIGIN = { x: 90, y: 560 };

const SNAPS: readonly Snap[] = [
  { x: 270, y: 150 },
  { x: 325, y: 230 },
  { x: 405, y: 230 },
  { x: 485, y: 230 },
  { x: 540, y: 360 },
  { x: 350, y: 470 },
  { x: 450, y: 560 },
  { x: 180, y: 255 },
  { x: 90, y: 150 },
  { x: 500, y: 112 },
];

/**
 * Фон страницы входа: чертёжный лист. Миллиметровка, рамка и штамп по ГОСТ 21.101,
 * план котельной; линии вычерчиваются при открытии, по трубопроводам идёт поток,
 * курсор-перекрестие перескакивает между точками привязки. Без анимации в системе - статичный чертёж.
 */
@Component({
  selector: 'app-blueprint',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true' },
  template: `
    <div class="frame"></div>

    <svg class="plan" viewBox="0 0 600 700" preserveAspectRatio="xMidYMid meet">
      <!-- Оси -->
      <g class="axes">
        @for (axis of verticalAxes; track axis.label) {
          <line [attr.x1]="axis.at" y1="62" [attr.x2]="axis.at" y2="640" />
          <circle class="bubble" [attr.cx]="axis.at" cy="45" r="13" />
          <text class="label" [attr.x]="axis.at" y="50">{{ axis.label }}</text>
        }
        @for (axis of horizontalAxes; track axis.label) {
          <line x1="52" [attr.y1]="axis.at" x2="585" [attr.y2]="axis.at" />
          <circle class="bubble" cx="35" [attr.cy]="axis.at" r="13" />
          <text class="label" x="35" [attr.y]="axis.at + 5">{{ axis.label }}</text>
        }
      </g>

      <!-- Стены: наружный контур и перегородки с проёмами -->
      <g class="walls">
        <rect class="d" pathLength="1" x="84" y="144" width="462" height="422" style="--d: 0.5s" />
        <rect class="d" pathLength="1" x="96" y="156" width="438" height="398" style="--d: 0.6s" />
        <path class="d" pathLength="1" d="M264 156 V395 M264 445 V554 M276 156 V395 M276 445 V554" style="--d: 0.8s" />
        <path class="d" pathLength="1" d="M276 354 H445 M495 354 H534 M276 366 H445 M495 366 H534" style="--d: 0.9s" />
        <path class="d thin" pathLength="1" d="M276 395 A50 50 0 0 1 326 445 M445 366 A50 50 0 0 0 495 416" style="--d: 1.1s" />
        <!-- Окна в наружных стенах -->
        <path class="d thin" pathLength="1" d="M150 144 V156 M210 144 V156 M180 144 V156 M84 440 H96 M84 500 H96 M84 470 H96" style="--d: 1.2s" />
      </g>

      <!-- Котлы с горелками -->
      <g class="equipment">
        @for (x of boilers; track x; let i = $index) {
          <rect class="d" pathLength="1" [attr.x]="x - 30" y="190" width="60" height="80" rx="4" [style.--d]="1.2 + i * 0.15 + 's'" />
          <circle class="d" pathLength="1" [attr.cx]="x" cy="230" r="15" [style.--d]="1.4 + i * 0.15 + 's'" />
          <path class="d thin" pathLength="1" [attr.d]="'M' + (x - 10) + ' 230 H' + (x + 10) + ' M' + x + ' 220 V240'" [style.--d]="1.5 + i * 0.15 + 's'" />
          <text class="note" [attr.x]="x" y="285">К-{{ i + 1 }}</text>
        }
        <!-- Насосы -->
        @for (x of pumps; track x; let i = $index) {
          <circle class="d" pathLength="1" [attr.cx]="x" cy="470" r="13" [style.--d]="1.6 + i * 0.1 + 's'" />
          <path class="d thin" pathLength="1" [attr.d]="'M' + (x - 7) + ' 477 L' + x + ' 462 L' + (x + 7) + ' 477 Z'" [style.--d]="1.7 + i * 0.1 + 's'" />
          <text class="note" [attr.x]="x" y="500">Н-{{ i + 1 }}</text>
        }
        <!-- Дымовая труба -->
        <circle class="d" pathLength="1" cx="500" cy="112" r="17" style="--d: 1.5s" />
        <circle class="d thin" pathLength="1" cx="500" cy="112" r="10" style="--d: 1.6s" />
        <path class="d thin" pathLength="1" d="M485 135 L500 126 M500 270 V129" style="--d: 1.7s" />
      </g>

      <!-- Трубопроводы: подача (Т1) и обратка (Т2), по ним идёт поток -->
      <g class="pipes">
        <path class="d supply" pathLength="1" [attr.d]="supply" style="--d: 1.8s" />
        <path class="flow supply" [attr.d]="supply" />
        <path class="d return" pathLength="1" [attr.d]="returnPipe" style="--d: 2s" />
        <path class="flow return" [attr.d]="returnPipe" />
        <text class="note pipe-label" x="560" y="168">Т1</text>
        <text class="note pipe-label" x="560" y="300">Т2</text>
      </g>

      <!-- Размеры -->
      <g class="dims">
        <path class="d thin" pathLength="1" d="M90 95 H540 M90 75 H540 M90 102 V68 M270 102 V88 M450 102 V88 M540 102 V68" style="--d: 2.2s" />
        <path class="d" pathLength="1" d="M85 100 L95 90 M265 100 L275 90 M445 100 L455 90 M535 100 L545 90 M85 80 L95 70 M535 80 L545 70" style="--d: 2.4s" />
        <text class="note" x="180" y="90">6000</text>
        <text class="note" x="360" y="90">6000</text>
        <text class="note" x="495" y="90">3000</text>
        <text class="note" x="315" y="70">15000</text>
      </g>

      <!-- Разрез 1-1 и обозначения помещений -->
      <g class="marks">
        <path class="d bold" pathLength="1" d="M58 255 H80 M550 255 H572" style="--d: 2.5s" />
        <path class="d thin" pathLength="1" d="M66 255 V238 M564 255 V238 M60 244 L66 236 L72 244 M558 244 L564 236 L570 244" style="--d: 2.6s" />
        <text class="label" x="66" y="230">1</text>
        <text class="label" x="564" y="230">1</text>

        <text class="room" x="405" y="320">Котельный зал</text>
        <text class="note" x="405" y="336">94,5 м²</text>
        <text class="room" x="405" y="530">Насосная</text>
        <text class="note" x="405" y="546">36,0 м²</text>
        <text class="room" x="180" y="330">Щитовая</text>
        <text class="note" x="180" y="346">78,2 м²</text>
        <text class="room title" x="315" y="618">План на отм. 0.000</text>
        <path class="d thin" pathLength="1" d="M235 626 H395" style="--d: 2.8s" />
      </g>

      <!-- Курсор-перекрестие с точкой привязки -->
      @if (cursor(); as at) {
        <g class="cursor" [style.transform]="'translate(' + at.x + 'px, ' + at.y + 'px)'">
          <path d="M-620 0 H-6 M6 0 H620 M0 -720 V-6 M0 6 V720" />
          <rect class="pick" x="-5" y="-5" width="10" height="10" />
          <rect class="snap" x="-9" y="-9" width="18" height="18" />
          <g class="readout">
            <rect x="14" y="10" width="118" height="20" rx="2" />
            <text x="20" y="24">X {{ coord(at.x, 'x') }}  Y {{ coord(at.y, 'y') }}</text>
          </g>
        </g>
      }
    </svg>

    <!-- Штамп (основная надпись, форма 3 по ГОСТ 21.101), 185 x 55 мм -->
    <svg class="stamp" viewBox="0 0 185 55">
      <rect class="d" pathLength="1" x="0.5" y="0.5" width="184" height="54" style="--d: 0.3s" />
      <path class="d thin" pathLength="1" style="--d: 0.6s"
        d="M7 0.5 V30 M17 0.5 V55 M27 0.5 V30 M37 0.5 V55 M52 0.5 V55 M62 0.5 V55
           M0.5 5 H62 M0.5 10 H62 M0.5 15 H62 M0.5 20 H62 M0.5 25 H62 M0.5 30 H62 M0.5 35 H62 M0.5 40 H62 M0.5 45 H62 M0.5 50 H62
           M62 15 H184.5 M62 30 H184.5 M132 15 V55 M147 15 V30 M162 15 V30 M132 20 H184.5" />
      <g class="stamp-text">
        <text x="3.5" y="28.6" class="xs">Изм.</text>
        <text x="12" y="28.6" class="xs">Кол.уч</text>
        <text x="22" y="28.6" class="xs">Лист</text>
        <text x="32" y="28.6" class="xs">№ док.</text>
        <text x="44.5" y="28.6" class="xs">Подп.</text>
        <text x="57" y="28.6" class="xs">Дата</text>
        <text x="1.5" y="33.8" class="xs start">Разраб.</text>
        <text x="1.5" y="38.8" class="xs start">Пров.</text>
        <text x="1.5" y="43.8" class="xs start">ГИП</text>
        <text x="1.5" y="48.8" class="xs start">Н. контр.</text>
        <text x="1.5" y="53.8" class="xs start">Утв.</text>
        <text x="123" y="9.6" class="lg">ИТ-2026-ПЗ</text>
        <text x="97" y="21.5" class="sm">Котельная</text>
        <text x="97" y="26.5" class="xs">План на отм. 0.000</text>
        <text x="97" y="44.5" class="md">Пояснительная записка</text>
        <text x="139.5" y="18.8" class="xs">Стадия</text>
        <text x="154.5" y="18.8" class="xs">Лист</text>
        <text x="173.5" y="18.8" class="xs">Листов</text>
        <text x="139.5" y="27" class="sm">П</text>
        <text x="154.5" y="27" class="sm">1</text>
        <text x="173.5" y="27" class="sm">1</text>
        <text x="158.25" y="41" class="sm">ООО «Институт</text>
        <text x="158.25" y="46.5" class="sm">Теплоэнергетики»</text>
      </g>
      <!-- Росчерки подписей -->
      <path class="d sign" pathLength="1" style="--d: 2.6s" d="M39 34 c2 -3 3 1 5 -2 s2 2 4 -1 c1 -1 2 2 3 0" />
      <path class="d sign" pathLength="1" style="--d: 2.9s" d="M39 39 c1 2 3 -3 4 -1 s1 2 3 -1 s2 1 4 -1" />
    </svg>
  `,
  styleUrl: './blueprint.scss',
})
export class Blueprint {
  protected readonly verticalAxes = [
    { label: '1', at: 90 },
    { label: '2', at: 270 },
    { label: '3', at: 450 },
    { label: '4', at: 540 },
  ];
  protected readonly horizontalAxes = [
    { label: 'А', at: 150 },
    { label: 'Б', at: 360 },
    { label: 'В', at: 560 },
  ];
  protected readonly boilers = [325, 405, 485];
  protected readonly pumps = [320, 380, 440];
  protected readonly supply = 'M325 190 V174 M405 190 V174 M485 190 V174 M300 174 H575 V640';
  protected readonly returnPipe = 'M345 270 V306 M425 270 V306 M505 270 V306 M300 306 H500 V470 H307 M333 470 H367 M393 470 H427 M453 470 H590 V640';

  protected readonly cursor = signal<Snap | null>(null);

  constructor() {
    const destroyRef = inject(DestroyRef);

    afterNextRender(() => {
      if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;

      let index = 0;
      let timer: ReturnType<typeof setInterval> | undefined;
      // Курсор появляется, когда чертёж почти готов, и дальше ходит по точкам привязки.
      const start = setTimeout(() => {
        this.cursor.set(SNAPS[0]);
        timer = setInterval(() => {
          index = (index + 1) % SNAPS.length;
          this.cursor.set(SNAPS[index]);
        }, 2600);
      }, 2400);

      destroyRef.onDestroy(() => {
        clearTimeout(start);
        clearInterval(timer);
      });
    });
  }

  /** Координата в миллиметрах от пересечения осей 1 и В, как в строке состояния САПР. */
  protected coord(value: number, axis: 'x' | 'y'): string {
    const units = axis === 'x' ? value - ORIGIN.x : ORIGIN.y - value;
    // Шаг привязки 50 мм, как в САПР.
    return (Math.round((units * MM_PER_UNIT) / 50) * 50).toString();
  }
}
