import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { AlertController, ToastController } from '@ionic/angular';
import type { Observable } from 'rxjs';

import type { ApiService } from './api.service';
import { money } from './format';
import type { IncomingOffer, MarketPlayerState } from './models';

/**
 * Betrag mit Einheit für Bestätigungen und Hinweise: 12500000 → "12.500.000 €", −300000 → "−300.000 €".
 * Das Leerzeichen ist geschützt, damit das € nicht allein in der nächsten Zeile landet.
 */
export function euros(value: number): string {
  return `${money(value)}\u00a0€`;
}

/** Ein Vorschlag neben dem Betragsfeld, z. B. "Marktwert" oder "+5 %". */
export interface PricePreset {
  label: string;
  value: number;
}

/** Auf volle Tausend runden, damit Vorschläge wie "+5 %" glatte Beträge ergeben. */
export function roundPrice(value: number): number {
  return Math.max(1, Math.round(value / 1000) * 1000);
}

/** Vorschläge ausgehend vom Marktwert, ohne doppelte Beträge. */
export function marketValuePresets(marketValue: number, extra: PricePreset[] = []): PricePreset[] {
  const presets: PricePreset[] = [
    ...extra,
    { label: 'Marktwert', value: marketValue },
    { label: '+5 %', value: roundPrice(marketValue * 1.05) },
    { label: '+10 %', value: roundPrice(marketValue * 1.1) },
  ];
  return presets.filter((p, i) => p.value > 0 && presets.findIndex((q) => q.value === p.value) === i);
}

/** Eine Aktion auf dem Transfermarkt: die Nachfrage davor, der Aufruf und die Meldung danach. */
export interface MarketAction {
  header: string;
  message: string;
  confirmText: string;
  destructive?: boolean;
  call: (api: ApiService, leagueId: string) => Observable<MarketPlayerState>;
  success: string;
}

type OwnPlayer = Pick<MarketPlayerState, 'playerId' | 'playerName' | 'marketValue'>;

export function acceptOffer({ playerId, playerName }: OwnPlayer, offer: IncomingOffer): MarketAction {
  return {
    header: 'Gebot annehmen?',
    message:
      `Gebot von ${offer.managerName} über ${euros(offer.price)} für ${playerName} annehmen? ` +
      `${playerName} gehört danach ${offer.managerName}, das lässt sich nicht rückgängig machen.`,
    confirmText: 'Annehmen',
    call: (api, leagueId) => api.acceptOffer(leagueId, playerId, offer.offerId),
    success: `${playerName} an ${offer.managerName} verkauft.`,
  };
}

export function declineOffer({ playerId, playerName }: OwnPlayer, offer: IncomingOffer): MarketAction {
  return {
    header: 'Gebot ablehnen?',
    message: `Gebot von ${offer.managerName} über ${euros(offer.price)} für ${playerName} ablehnen?`,
    confirmText: 'Ablehnen',
    destructive: true,
    call: (api, leagueId) => api.declineOffer(leagueId, playerId, offer.offerId),
    success: 'Gebot abgelehnt.',
  };
}

/** Das Angebot von Kickbase annehmen: Es kauft jeden eigenen Spieler sofort zum Marktwert. */
export function sellToKickbase({ playerId, playerName, marketValue }: OwnPlayer): MarketAction {
  return {
    header: 'An Kickbase verkaufen?',
    message:
      `${playerName} sofort für ${euros(marketValue)} an Kickbase verkaufen? ` +
      'Das lässt sich nicht rückgängig machen.',
    confirmText: 'Verkaufen',
    destructive: true,
    call: (api, leagueId) => api.sellToKickbase(leagueId, playerId, marketValue),
    success: `${playerName} für ${euros(marketValue)} an Kickbase verkauft.`,
  };
}

/** Text für einen fehlgeschlagenen Aufruf: der deutsche Fehlertext der Api oder ein allgemeiner. */
export function actionError(
  error: unknown,
  fallback = 'Das hat nicht geklappt. Bitte später noch einmal versuchen.',
): string {
  if (error instanceof HttpErrorResponse) {
    const text = (error.error as { error?: unknown } | null)?.error;
    if (typeof text === 'string' && text.trim()) {
      return text;
    }
    if (error.status === 0) {
      return 'Server nicht erreichbar.';
    }
  }
  return fallback;
}

/** Bestätigungen und Meldungen für die Aktionen auf dem Transfermarkt. */
@Injectable({ providedIn: 'root' })
export class ActionDialogs {
  private readonly alerts = inject(AlertController);
  private readonly toasts = inject(ToastController);

  /** Fragt nach; true nur, wenn der Benutzer ausdrücklich bestätigt. */
  async confirm(header: string, message: string, confirmText: string, destructive = false): Promise<boolean> {
    const alert = await this.alerts.create({
      header,
      message,
      buttons: [
        { text: 'Abbrechen', role: 'cancel' },
        { text: confirmText, role: destructive ? 'destructive' : 'confirm' },
      ],
    });
    await alert.present();
    const { role } = await alert.onDidDismiss();
    return role === 'confirm' || role === 'destructive';
  }

  async toast(message: string, color?: 'success' | 'danger' | 'warning'): Promise<void> {
    const toast = await this.toasts.create({
      message,
      color,
      duration: color === 'danger' ? 4000 : 2500,
      position: 'bottom',
    });
    await toast.present();
  }

  async error(error: unknown, fallback?: string): Promise<void> {
    await this.toast(actionError(error, fallback), 'danger');
  }
}
