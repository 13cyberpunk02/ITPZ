import { Location } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TuiButton } from '@taiga-ui/core';
import { LostState } from '../../shared/brand/lost-state';

/** Адрес, которого нет в системе. */
@Component({
  selector: 'app-not-found-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [LostState, RouterLink, TuiButton],
  template: `
    <app-lost-state code="404" heading="Такой страницы нет" text="Возможно, адрес набран с ошибкой или страница была перенесена.">
      <a tuiButton routerLink="/projects" size="m" iconStart="@tui.folder-open">К проектам</a>
      <button tuiButton type="button" appearance="secondary" size="m" iconStart="@tui.arrow-left" (click)="back()">Назад</button>
    </app-lost-state>
  `,
})
export class NotFoundPage {
  private readonly location = inject(Location);

  protected back(): void {
    this.location.back();
  }
}
