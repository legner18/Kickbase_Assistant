import { TestBed } from '@angular/core/testing';

import type { MarketPlayerState } from '../core/models';
import { RefreshService } from '../core/refresh.service';
import { answer, clickButton, pageTest, settle, textOf } from '../testing/page-test';

import { MarketActionsComponent } from './market-actions.component';

describe('Karte "Transfermarkt"', () => {
  const state = (changes: Partial<MarketPlayerState> = {}): MarketPlayerState => ({
    playerId: 'p1',
    playerName: 'Max Muster',
    marketValue: 5_000_000,
    listed: true,
    askingPrice: 5_000_000,
    expiresAt: null,
    offerCount: 0,
    isMine: false,
    sellerName: null,
    myOffer: null,
    incomingOffers: [],
    budget: {
      balance: 20_000_000,
      openOffersTotal: 0,
      balanceAfterOffers: 20_000_000,
      teamValue: 100_000_000,
      floor: -33_000_000,
    },
    ...changes,
  });

  async function open(initial = state()) {
    const test = pageTest();
    const fixture = await test.open(MarketActionsComponent, { playerId: 'p1' });
    await answer(fixture, test.requests()[0], initial);
    return { ...test, fixture };
  }

  it('lädt still neu', async () => {
    const { fixture, notify, requests } = await open();
    await notify(fixture);
    expect(textOf(fixture)).toContain('5.000.000 €');

    await answer(fixture, requests()[0], state({ askingPrice: 6_000_000 }));
    expect(textOf(fixture)).toContain('6.000.000 €');
  });

  it('holt ein Neuladen nach, das bei offenem Betragsfeld ausgefallen ist', async () => {
    const { fixture, notify, requests } = await open();
    await clickButton(fixture, 'Bieten');
    await notify(fixture);
    await notify(fixture);
    expect(requests()).toHaveLength(0);

    await clickButton(fixture, 'Abbrechen');
    const missed = requests();
    expect(missed).toHaveLength(1);
    await answer(fixture, missed[0], state({ listed: false, askingPrice: null }));
    expect(textOf(fixture)).toContain('Steht nicht auf dem Transfermarkt');
    expect(requests()).toHaveLength(0);
  });

  it('lässt einen eingetippten Betrag stehen, wenn die neuen Daten erst danach kommen', async () => {
    const { fixture, notify, requests } = await open();
    await notify(fixture);
    const [late] = requests();
    await clickButton(fixture, 'Bieten');
    const input = (fixture.nativeElement as HTMLElement).querySelector('app-price-editor ion-input')!;
    input.dispatchEvent(new CustomEvent('ionInput', { detail: { value: '6123456' } }));
    await settle(fixture);

    await answer(fixture, late, state({ marketValue: 5_150_000, askingPrice: 5_150_000 }));
    expect(textOf(fixture, 'app-price-editor .preview')).toContain('6.123.456 €');

    await clickButton(fixture, 'Abbrechen');
    expect(requests()).toHaveLength(1);
  });

  it('fragt nach einem Gebot nicht noch einmal nach - die Antwort ist schon der neue Stand', async () => {
    const { fixture, notify, requests } = await open();
    await clickButton(fixture, 'Bieten');
    await notify(fixture);
    await clickButton(fixture, 'Bieten');
    const [bid] = requests();
    expect(bid.request.method).toBe('POST');

    await answer(fixture, bid, state({ myOffer: { offerId: 'o1', price: 5_000_000 } }));
    expect(textOf(fixture)).toContain('Gebot ändern');
    expect(requests()).toHaveLength(0);
    expect(TestBed.inject(RefreshService).tick()).toBe(2); // die anderen Seiten laden trotzdem neu
  });

  it('verkauft einen eigenen Spieler auch ohne Angebot auf dem Markt an Kickbase', async () => {
    const mine = { isMine: true, listed: false, askingPrice: null };
    const { fixture, requests } = await open(state(mine));
    expect(textOf(fixture, 'app-offer-list')).toContain('Kickbase');

    await clickButton(fixture, 'Annehmen');
    const [sell] = requests();
    expect(sell.request.url).toContain('/market/p1/sell');
    expect(sell.request.body).toEqual({ price: 5_000_000 });

    await answer(fixture, sell, state({ ...mine, isMine: false }));
    expect(textOf(fixture)).not.toContain('Annehmen');
  });

  it('lädt nach einem Gebot doch noch einmal, wenn währenddessen eine Nachricht kommt', async () => {
    const { fixture, notify, requests } = await open();
    await clickButton(fixture, 'Bieten');
    await clickButton(fixture, 'Bieten');
    const [bid] = requests();
    await notify(fixture);
    expect(requests()).toHaveLength(0);

    await answer(fixture, bid, state({ myOffer: { offerId: 'o1', price: 5_000_000 } }));
    expect(requests().map((request) => request.request.method)).toEqual(['GET']);
  });

  it('lädt nach einem fehlgeschlagenen Gebot den echten Stand, sobald das Betragsfeld zu ist', async () => {
    const { fixture, requests } = await open();
    await clickButton(fixture, 'Bieten');
    await clickButton(fixture, 'Bieten');
    await answer(fixture, requests()[0], { error: 'Kickbase ist gerade nicht erreichbar.' }, 502);
    expect(requests()).toHaveLength(0);

    await clickButton(fixture, 'Abbrechen');
    await answer(fixture, requests()[0], state({ myOffer: { offerId: 'o1', price: 5_000_000 } }));
    expect(textOf(fixture)).toContain('Gebot ändern');
    expect(requests()).toHaveLength(0);
  });
});
