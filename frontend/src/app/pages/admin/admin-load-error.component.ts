import { Component, input, output, ChangeDetectionStrategy } from '@angular/core';

@Component({
  selector: 'app-admin-load-error',
  template: `
    <div class="card" role="alert">
      <p>{{ message() }}</p>
      <button type="button" (click)="retry.emit()">Erneut versuchen</button>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    .card {
      padding: 2.5rem 1rem;
      text-align: center;
      color: var(--text-secondary);
    }

    p {
      margin: 0 0 1rem;
    }
  `,
})
export class AdminLoadErrorComponent {
  readonly message = input.required<string>();
  readonly retry = output<void>();
}
