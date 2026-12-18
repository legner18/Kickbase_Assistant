import type { PreparedBid, PreparedBids } from '../core/models';
import { answer, clickButton, pageTest, textOf } from '../testing/page-test';

import { PreparedBidsPage } from './prepared-bids.page';

describe('Vorgemerkte Gebote', () => {
  const bid: PreparedBid = {
    id: 5,
    playerId: 'p1',
    playerName: 'Max Muster',
    position: 3,
    teamName: 'Verein',
    price: 6_000_000,
    marketValue: 5_000_000,
    listed: true,
    expiresAt: null,
    status: 'Prepared',
    error: null,
    sentAt: null,
    createdAt: '2026-12-18T10:00:00Z',
  };
  const bids = (...items: PreparedBid[]): PreparedBids => ({
    items,
    budget: {
      balance: 20_000_000,
      openOffersTotal: 0,
      balanceAfterOffers: 20_000_000,
      teamValue: 100_000_000,
      floor: -33_000_000,
    },
    preparedTotal: items.reduce((sum, item) => sum + item.price, 0),
    balanceAfterAll: 14_000_000,
    withinLimit: true,
  });

  async function open() {
    const test = pageTest();
    const fixture = await test.open(PreparedBidsPage);
    await answer(fixture, test.requests()[0], bids(bid));
    return { ...test, fixture };
  }

  it('holt ein Neuladen nach, das beim Ändern eines Preises ausgefallen ist', async () => {
    const { fixture, notify, requests } = await open();
    await clickButton(fixture, 'Preis ändern');
    await notify(fixture);
    expect(requests()).toHaveLength(0);

    await clickButton(fixture, 'Abbrechen');
    const missed = requests();
    expect(missed).toHaveLength(1);
    await answer(fixture, missed[0], bids({ ...bid, listed: false }));
    expect(textOf(fixture)).toContain('nicht mehr auf dem Markt');
    expect(requests()).toHaveLength(0);
  });

  it('lädt weiter von selbst, wenn das Gebot mit offenem Betragsfeld anderswo gelöscht wurde', async () => {
    const { fixture, notify, requests } = await open();
    await notify(fixture);
    const [running] = requests();
    await clickButton(fixture, 'Preis ändern');
    await answer(fixture, running, bids());
    expect(textOf(fixture)).not.toContain('Max Muster');

    await notify(fixture);
    expect(requests()).toHaveLength(1);
  });

  it('zeigt ein gelöschtes Gebot nicht wieder an, wenn eine ältere Antwort später kommt', async () => {
    const { fixture, notify, requests } = await open();
    await notify(fixture);
    const [late] = requests();
    await clickButton(fixture, 'Löschen');
    const [deletion] = requests();
    expect(deletion.request.method).toBe('DELETE');
    await answer(fixture, deletion, bids());
    expect(textOf(fixture)).not.toContain('Max Muster');

    await answer(fixture, late, bids(bid));
    expect(textOf(fixture)).not.toContain('Max Muster');
  });

  it('fragt nach einer Änderung nicht noch einmal nach - die Antwort ist schon der neue Stand', async () => {
    const { fixture, notify, requests } = await open();
    await clickButton(fixture, 'Preis ändern');
    await notify(fixture);
    await clickButton(fixture, 'Speichern');
    const [change] = requests();
    expect(change.request.method).toBe('PUT');
    await answer(fixture, change, bids({ ...bid, price: 7_000_000 }));
    expect(textOf(fixture)).toContain('7.000.000');
    expect(requests()).toHaveLength(0);
  });

  it('lädt nach einer Aktion doch noch einmal, wenn währenddessen eine Nachricht kommt', async () => {
    const { fixture, notify, requests } = await open();
    await clickButton(fixture, 'Abschicken');
    const [sending] = requests();
    await notify(fixture);
    const sent = bids({ ...bid, status: 'Sent', sentAt: '2026-12-18T10:05:00Z' });
    await answer(fixture, sending, { results: [{ id: 5, ok: true, error: null }], bids: sent });
    const [again] = requests();
    expect(again.request.method).toBe('GET');
    await answer(fixture, again, sent);

    await clickButton(fixture, 'Löschen');
    const [deletion] = requests();
    await notify(fixture);
    await answer(fixture, deletion, bids());
    expect(requests().map((request) => request.request.method)).toEqual(['GET']);
  });

  it('lädt nach einer gescheiterten Änderung den echten Stand', async () => {
    const { fixture, requests } = await open();
    await clickButton(fixture, 'Löschen');
    await answer(fixture, requests()[0], { error: 'Vorbereitetes Gebot nicht gefunden.' }, 404);

    await answer(fixture, requests()[0], bids());
    expect(textOf(fixture)).not.toContain('Max Muster');
    expect(requests()).toHaveLength(0);
  });

  it('zeigt nach einem Fehler beim Abschicken, was trotzdem abgeschickt ist', async () => {
    const { fixture, requests } = await open();
    await clickButton(fixture, 'Abschicken');
    await answer(fixture, requests()[0], { error: 'Kickbase ist gerade nicht erreichbar.' }, 502);

    await answer(fixture, requests()[0], bids({ ...bid, status: 'Sent', sentAt: '2026-12-18T10:05:00Z' }));
    expect(textOf(fixture)).toContain('auf dem Markt abgeschickt');
    expect(requests()).toHaveLength(0);
  });
});
