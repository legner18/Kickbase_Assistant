import { TestBed } from '@angular/core/testing';

import { dayAndTime } from '../core/format';
import type { MarketScanEntry } from '../core/models';
import { SettingsService } from '../core/settings.service';
import { answer, pageTest, settle, textOf } from '../testing/page-test';

import { MarketPage } from './market.page';

describe('Transfermarkt', () => {
  const inHours = (hours: number) => new Date(Date.now() + hours * 3_600_000).toISOString();
  const entry = (playerName: string, changes: Partial<MarketScanEntry> = {}): MarketScanEntry => ({
    playerId: playerName,
    playerName,
    teamId: 't1',
    teamName: 'Verein',
    position: 3,
    price: 5_000_000,
    offerCount: 0,
    expiresAt: inHours(2),
    lastValueUpdateAt: null,
    momentumScore: 50,
    lineupScore: 50,
    fixtureScore: 50,
    overallScore: 50,
    marketValueChangeAbs: null,
    marketValueChangePercent: null,
    dayChangeAbs: null,
    dayChangePercent: null,
    ownerManagerName: null,
    isMine: false,
    ownOfferPrice: null,
    scannedAt: inHours(0),
    ...changes,
  });

  async function open(...entries: MarketScanEntry[]) {
    const test = pageTest();
    const fixture = await test.open(MarketPage);
    await answer(fixture, test.requests()[0], entries);
    const root = fixture.nativeElement as HTMLElement;
    return {
      ...test,
      fixture,
      /** Spieler und Trennlinien von oben nach unten. */
      list: () => [...root.querySelectorAll('.title h3, .divider')].map((element) => element.textContent?.trim()),
      show: async (section: string) => {
        root.querySelector('.view')!.dispatchEvent(new CustomEvent('ionChange', { detail: { value: section } }));
        await settle(fixture);
      },
    };
  }

  it('trennt nach Ablauf sortiert an jedem Marktwert-Update, Angebote von Managern kommen zuletzt', async () => {
    const [first, second] = [inHours(5), inHours(29)];
    const { list } = await open(
      entry('Von Anna', { ownerManagerName: 'Anna', expiresAt: null }),
      entry('Übermorgen', { expiresAt: inHours(30), lastValueUpdateAt: second }),
      entry('Danach', { expiresAt: inHours(11), lastValueUpdateAt: first }),
      entry('Gleich danach', { expiresAt: inHours(10), lastValueUpdateAt: first }),
      entry('Davor', { expiresAt: inHours(4) }),
    );

    expect(list()).toEqual([
      'Davor',
      `Marktwert-Update · ${dayAndTime(first)}`,
      'Gleich danach',
      'Danach',
      `Marktwert-Update · ${dayAndTime(second)}`,
      'Übermorgen',
      'Von Managern angeboten',
      'Von Anna',
    ]);
  });

  it('zieht keine Linie mehr für ein Update, das vorbei ist', async () => {
    const { list } = await open(entry('A', { lastValueUpdateAt: inHours(-1) }));
    expect(list()).toEqual(['A']);
  });

  it('trennt nur nach Ablauf und merkt sich die gewählte Sortierung', async () => {
    const { fixture, list } = await open(
      entry('Günstig', { price: 1, lastValueUpdateAt: inHours(1) }),
      entry('Teuer', { price: 2, lastValueUpdateAt: inHours(1) }),
    );
    expect(list()).toHaveLength(3);

    const select = (fixture.nativeElement as HTMLElement).querySelector('ion-select')!;
    select.dispatchEvent(new CustomEvent('ionChange', { detail: { value: 'price' } }));
    await settle(fixture);

    expect(list()).toEqual(['Teuer', 'Günstig']);
    expect(TestBed.inject(SettingsService).marketSort()).toBe('price');
  });

  it('zeigt die erwarteten Punkte und sortiert danach, ohne Prognose zuletzt', async () => {
    const forecast = (expectedPoints: number) => ({
      expectedPoints,
      pointsIfPlaying: expectedPoints + 20,
      low: 20,
      high: 150,
      startProbability: 0.8,
      substituteProbability: 0.1,
      substitutePoints: 10,
      factors: [],
      match: null,
    });
    const { fixture, list } = await open(
      entry('Alter Server', { overallScore: 90 }),
      entry('Wenig', { overallScore: 80, forecast: forecast(35.4) }),
      entry('Viel', { overallScore: 20, forecast: forecast(88.6) }),
    );

    const select = (fixture.nativeElement as HTMLElement).querySelector('ion-select')!;
    select.dispatchEvent(new CustomEvent('ionChange', { detail: { value: 'points' } }));
    await settle(fixture);

    expect(list()).toEqual(['Viel', 'Wenig', 'Alter Server']);
    expect(textOf(fixture, '.points')).toBe('≈ 89 Pkt.');
    expect((fixture.nativeElement as HTMLElement).querySelectorAll('.points')).toHaveLength(2);
  });

  it('zeigt mein Gebot in der Liste und unter "Gebote" nur Spieler mit Gebot', async () => {
    const { fixture, list, show } = await open(
      entry('Ohne'),
      entry('Mit', { ownOfferPrice: 5_100_000 }),
      entry('Auch', { ownOfferPrice: 2_000_000, expiresAt: inHours(1) }),
    );
    expect(list()).toHaveLength(3);
    expect(textOf(fixture, '.bid')).toBe('2.000.000');

    await show('bids');

    expect(list()).toEqual(['Auch', 'Mit']);
    expect(textOf(fixture, '.sum')).toBe('2 offene Gebote · 7.100.000 €');
  });

  it('zeigt meine Angebote nur unter "Verkauf" und fragt Kickbase erst dort', async () => {
    const { fixture, list, show, requests } = await open(
      entry('Meiner', { isMine: true, ownerManagerName: 'Ich', expiresAt: null, offerCount: 2 }),
      entry('Anderer'),
    );
    expect(list()).toEqual(['Anderer']);
    expect(textOf(fixture, '[value=sell] .count')).toBe('2');
    expect(requests()).toHaveLength(0);

    await show('sell');

    expect(requests().map((request) => request.request.url)).toEqual(['https://server.test/api/leagues/t1/my-sales']);
  });
});
