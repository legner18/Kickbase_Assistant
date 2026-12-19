import { Component, inject, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../../core/auth.service';

/**
 * Rahmen des Admin-Bereichs. Der Guard läuft nur beim Öffnen: Meldet sich auf dieser Seite jemand
 * ohne Admin-Rechte an, bleibt die Adresse stehen - deshalb prüft der Rahmen selbst noch einmal.
 */
@Component({
  selector: 'app-admin',
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  templateUrl: './admin.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './admin.component.css',
})
export class AdminComponent {
  protected readonly auth = inject(AuthService);

  protected readonly tabs = [
    { path: '/admin/benutzer', label: 'Benutzer' },
    { path: '/admin/daten', label: 'Daten' },
    { path: '/admin/laeufe', label: 'Läufe' },
    { path: '/admin/server', label: 'Server' },
    { path: '/admin/datenbank', label: 'Datenbank' },
  ];
}
