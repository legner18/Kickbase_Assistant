import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../../core/auth.service';

/**
 * Anmeldung mit dem Kickbase-Konto (E-Mail + Passwort wie in der Kickbase-App). Neue Konten
 * warten, bis der Admin sie freigibt.
 */
@Component({
  selector: 'app-login',
  imports: [FormsModule],
  template: `
    <main class="login">
      <form class="card" (ngSubmit)="submit()" autocomplete="on">
        <div class="brand">
          <svg viewBox="0 0 24 24" class="brand-icon" aria-hidden="true">
            <path d="M12 2 2 7l10 5 10-5-10-5Z" /><path d="m2 17 10 5 10-5" /><path d="m2 12 10 5 10-5" />
          </svg>
          <span>Kickbase Assistant</span>
        </div>

        <p class="intro">Melde dich mit deinem Kickbase-Konto an.</p>

        <label for="email">E-Mail</label>
        <input
          id="email"
          name="email"
          type="email"
          autocomplete="username"
          required
          [(ngModel)]="email"
          [disabled]="busy()"
          autofocus
        />

        <label for="password">Kickbase-Passwort</label>
        <input
          id="password"
          name="password"
          type="password"
          autocomplete="current-password"
          required
          [(ngModel)]="password"
          [disabled]="busy()"
          (keyup.enter)="submit()"
        />

        @if (error(); as text) {
          <p class="message" [class.info]="waiting()" role="alert">{{ text }}</p>
        }

        <button type="submit" class="primary" [disabled]="busy() || !email || !password">Anmelden</button>
        <p class="hint">
          Dein Passwort geht verschlüsselt an diesen Server, der damit für dich bei Kickbase lädt. Neue
          Konten werden erst nach Freigabe durch den Admin freigeschaltet.
        </p>
      </form>
    </main>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    .login {
      display: grid;
      place-items: center;
      min-height: 100dvh;
      padding: 1rem;
      background: var(--surface-page);
    }
    form {
      display: flex;
      flex-direction: column;
      gap: 0.6rem;
      width: min(100%, 380px);
      padding: 1.5rem;
    }
    .brand {
      display: flex;
      align-items: center;
      gap: 0.65rem;
      margin-bottom: 0.75rem;
      font-family: var(--font-display);
      font-size: 1.25rem;
      font-weight: 600;
      text-transform: uppercase;
    }
    .brand-icon {
      width: 34px;
      height: 34px;
      padding: 7px;
      border-radius: 50%;
      background: var(--primary);
      color: var(--primary-ink);
      fill: none;
      stroke: currentColor;
      stroke-width: 2;
      stroke-linejoin: round;
    }
    label {
      font-size: 0.875rem;
      color: var(--text-muted);
    }
    #email,
    #password {
      padding: 0.65rem 0.75rem;
      border: 1px solid var(--border-strong);
      border-radius: var(--radius);
      background: var(--surface-inset);
      color: var(--text-primary);
      font: inherit;
    }
    #email:focus-visible,
    #password:focus-visible {
      outline: none;
      box-shadow: var(--focus-ring);
    }
    .intro {
      margin: 0 0 0.25rem;
      color: var(--text-muted);
    }
    button {
      margin-top: 0.4rem;
    }
    .message {
      margin: 0;
      color: var(--status-serious);
    }
    .message.info {
      color: var(--text-primary);
    }
    .hint {
      margin: 0.25rem 0 0;
      font-size: 0.8125rem;
      color: var(--text-muted);
    }
  `,
})
export class LoginComponent {
  protected readonly auth = inject(AuthService);

  protected email = '';
  protected password = '';
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  /** Konto angelegt, wartet auf Freigabe: kein Fehler, sondern ein Hinweis. */
  protected readonly waiting = signal(false);

  async submit(): Promise<void> {
    if (!this.email || !this.password || this.busy()) {
      return;
    }

    this.busy.set(true);
    this.error.set(null);
    this.waiting.set(false);
    try {
      await this.auth.login(this.email.trim(), this.password);
      this.password = '';
    } catch (error) {
      this.waiting.set(error instanceof HttpErrorResponse && error.status === 403 && error.error?.title === 'Pending');
      this.error.set(describe(error));
    } finally {
      this.busy.set(false);
    }
  }
}

function describe(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    switch (error.status) {
      case 401:
        return 'E-Mail oder Passwort stimmt nicht (so wie bei Kickbase).';
      case 403:
        return typeof error.error?.detail === 'string' ? error.error.detail : 'Dein Konto ist noch nicht freigegeben.';
      case 502:
        return 'Kickbase ist gerade nicht erreichbar. Versuch es gleich noch einmal.';
      case 429:
        return 'Zu viele Versuche. Warte eine Minute.';
      case 503:
        return 'Auf dem Server fehlt noch der Schlüssel für die Kickbase-Passwörter.';
      case 0:
        return 'Der Server ist gerade nicht erreichbar.';
    }
  }
  return 'Die Anmeldung hat nicht geklappt.';
}
