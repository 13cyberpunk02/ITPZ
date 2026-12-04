import { Component, input } from '@angular/core';

@Component({
  selector: 'app-workspace-page',
  template: `<div class="page"><h1>Проект {{ id() }}</h1></div>`,
})
export class WorkspacePage {
  readonly id = input.required<string>();
}
