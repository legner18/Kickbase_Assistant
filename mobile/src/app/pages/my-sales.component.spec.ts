import { TestBed } from '@angular/core/testing';

import { ActionDialogs } from '../core/market-actions';
import type { MySale } from '../core/models';
import { RefreshService } from '../core/refresh.service';
import { answer, clickButton, pageTest, textOf } from '../testing/page-test';

import { MySalesComponent } from './my-sales.component';

describe('Markt → "Verkauf"', () => {
  const sale = (changes: Partial<MySale> = {}): MySale => ({
    playerId: 'p1',
    playerName: 'Max Muster',
    position: 3,
    teamId: 't1',
    teamName: 'Verein',
    marketValue: 5_000_000,
    askingPrice: 6_000_000,
    offers: [
      { offerId: 'o1', managerId: 'm2', managerName: 'Anna', price: 5_400_000 },
      { offerId: 'o2', managerId: 'm3', managerName: 'Chris', price: 4_900_000 },
    ],
    ...changes,
  });

  async function open(...sales: MySale[]) {
    const test = pageTest();
    const fixture = await test.open(MySalesComponent);
    await answer(fixture, test.requests()[0], sales);
    return { ...test, fixture };
  }

  it('zeigt alle Gebote im Vergleich zum Marktwert, den Kickbase zahlt', async () => {
    const { fixture } = await open(sale());
    const rows = [...(fixture.nativeElement as HTMLElement).querySelectorAll('app-offer-list ion-label')].map((label) =>
      [...label.children].map((line) => line.textContent?.replace(/\s+/g, ' ').trim()),
    );
    expect(rows).toEqual([
      ['Anna', '5.400.000 €', '+400.000 zum MW'],
      ['Chris', '4.900.000 €', '−100.000 zum MW'],
      ['Kickbase', '5.000.000 €', 'sofort, zum Marktwert'],
    ]);
  });

  it('nimmt ein Gebot an und lädt danach überall den neuen Stand', async () => {
    const { fixture, requests } = await open(sale());
    await clickButton(fixture, 'Annehmen');
    const [accept] = requests();
    expect(accept.request.method).toBe('POST');
    expect(accept.request.url).toContain('/market/p1/offers/o1/accept');

    await answer(fixture, accept, {});
    expect(TestBed.inject(RefreshService).tick()).toBe(1);
    const reloads = requests();
    expect(reloads.at(-1)?.request.url).toContain('/my-sales');
    await answer(fixture, reloads.at(-1)!, []);
    expect(textOf(fixture)).toContain('Du bietest gerade keinen Spieler an.');
  });

  it('verkauft an Kickbase mit dem angezeigten Marktwert', async () => {
    const { fixture, requests } = await open(sale({ offers: [] }));
    await clickButton(fixture, 'Annehmen');
    const [sell] = requests();
    expect(sell.request.url).toContain('/market/p1/sell');
    expect(sell.request.body).toEqual({ price: 5_000_000 });
  });

  it('schickt ohne Bestätigung nichts ab', async () => {
    const { fixture, requests } = await open(sale({ offers: [] }));
    const confirm = vi.spyOn(TestBed.inject(ActionDialogs), 'confirm').mockResolvedValue(false);
    await clickButton(fixture, 'Annehmen');
    expect(confirm).toHaveBeenCalledOnce();
    expect(requests()).toHaveLength(0);
  });

  it('lädt auch nach einem Fehler neu, z. B. weil das Gebot zurückgezogen ist', async () => {
    const { fixture, requests } = await open(sale());
    await clickButton(fixture, 'Ablehnen');
    await answer(fixture, requests()[0], { error: 'Dieses Gebot gibt es nicht (mehr).' }, 409);
    await answer(fixture, requests()[0], [sale({ offers: [] })]);
    expect(textOf(fixture)).not.toContain('Anna');
  });
});
