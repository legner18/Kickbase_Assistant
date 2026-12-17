import { Injectable, inject, signal } from '@angular/core';
import { SwUpdate, VersionReadyEvent } from '@angular/service-worker';
import { filter } from 'rxjs';

// Nur Chromium-Browser kennen dieses Event, in den TypeScript-Typen fehlt es deshalb.
interface BeforeInstallPromptEvent extends Event {
  prompt(): Promise<{ outcome: 'accepted' | 'dismissed' }>;
}

@Injectable({ providedIn: 'root' })
export class AppInstallService {
  private readonly swUpdate = inject(SwUpdate);
  private readonly installPrompt = signal<BeforeInstallPromptEvent | null>(null);

  readonly canInstall = this.installPrompt.asReadonly();
  readonly isInstalled = signal(window.matchMedia('(display-mode: standalone)').matches);
  readonly updateReady = signal(false);

  constructor() {
    window.addEventListener('beforeinstallprompt', (event) => {
      event.preventDefault();
      this.installPrompt.set(event as BeforeInstallPromptEvent);
    });
    window.addEventListener('appinstalled', () => {
      this.installPrompt.set(null);
      this.isInstalled.set(true);
    });

    this.swUpdate.versionUpdates
      .pipe(filter((event): event is VersionReadyEvent => event.type === 'VERSION_READY'))
      .subscribe(() => this.updateReady.set(true));
  }

  async install(): Promise<void> {
    const prompt = this.installPrompt();
    if (!prompt) {
      return;
    }
    await prompt.prompt();
    // Der Browser erlaubt prompt() pro Event nur einmal, egal wie die Antwort ausfällt.
    this.installPrompt.set(null);
  }

  reload(): void {
    window.location.reload();
  }
}
