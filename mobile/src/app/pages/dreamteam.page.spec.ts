import type { TestRequest } from '@angular/common/http/testing';
import { Component, ViewContainerRef, inject } from '@angular/core';
import type { ComponentFixture } from '@angular/core/testing';
import { TestBed } from '@angular/core/testing';
import { AlertController } from '@ionic/angular';

import type { DreamTeam, DreamTeamPlan, DreamTeamPlayer } from '../core/dreamteam';
import { DreamTeamService } from '../core/dreamteam';
import type { PageTest } from '../testing/page-test';
import { answer, clickButton, pageTest, pause, settle, textOf } from '../testing/page-test';

import { DreamTeamPage } from './dreamteam.page';

/** Hängt eine Seite ein wie Ionic; zum Verdecken nimmt Ionic sie nur aus der Änderungserkennung. */
@Component({ template: '' })
class StackPage {
  readonly pages = inject(ViewContainerRef);
}

describe('Dreamteam', () => {
  const player = (name: string, position: number, ownerName: string | null = null): DreamTeamPlayer => ({
    playerId: name,
    name,
    position,
    teamName: 'Verein',
    marketValue: 10_000_000,
    expectedPoints: 80,
    formPoints: 80,
    startProbability: 1,
    averagePoints: 80,
    status: 0,
    ownedByMe: false,
    ownerName,
  });
  const positions: Record<string, number[]> = {
    '4-4-2': [1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4],
    '3-5-2': [1, 2, 2, 2, 3, 3, 3, 3, 3, 4, 4],
  };
  /** Elf, deren letzter Stürmer `owner` gehört. */
  const eleven = (owner: string, formation = '4-4-2') =>
    positions[formation].map((position, i) => player(`Nr${i}`, position, i === 10 ? owner : null));
  const suggestion = (owner: string, formation = '4-4-2'): DreamTeam => ({
    formation,
    formations: ['4-4-2', '3-5-2'],
    budget: null,
    includeInjured: false,
    players: eleven(owner, formation),
    totalMarketValue: 110_000_000,
    totalExpectedPoints: 880,
    candidateCount: 400,
    ownSquadValue: 90_000_000,
    ownBalance: 5_000_000,
    ownBudget: 95_000_000,
    message: null,
  });
  const plan = (keeper: string): DreamTeamPlan => ({
    formation: '4-4-2',
    budget: null,
    useOwnBudget: false,
    includeInjured: false,
    slots: [player(keeper, 1), ...eleven('Tom').slice(1)],
    totalMarketValue: 110_000_000,
    totalExpectedPoints: 880,
    removedCount: 0,
    updatedAt: '2026-12-18T10:00:00Z',
  });

  /** Seite öffnen und beide Anfragen beantworten; `saved` ist der gespeicherte Plan, falls es einen gibt. */
  async function open(saved: DreamTeamPlan | null) {
    const test = pageTest();
    const fixture = await test.open(DreamTeamPage);
    await answer(fixture, test.requests()[0], saved, saved ? 200 : 204);
    await answer(fixture, test.requests()[0], suggestion('Tom'));
    return { ...test, fixture };
  }

  /** Torwart tauschen, wie nach dem Antippen eines Platzes. */
  async function swapKeeper(fixture: ComponentFixture<DreamTeamPage>, name: string): Promise<void> {
    const page = fixture.componentInstance as unknown as {
      picking: { set(value: object): void };
      put(player: DreamTeamPlayer): void;
    };
    page.picking.set({ position: 1, index: 0, current: null });
    page.put(player(name, 1));
    await settle(fixture);
  }

  /** Wartende Änderung abschicken, ohne die Wartezeit abzuwarten. */
  async function save(fixture: ComponentFixture<unknown>): Promise<void> {
    void TestBed.inject(DreamTeamService).flush();
    await settle(fixture);
  }

  /** Zum Aktualisieren herunterziehen. */
  async function pull(fixture: ComponentFixture<unknown>): Promise<void> {
    const refresher = (fixture.nativeElement as HTMLElement).querySelector('ion-refresher')!;
    Object.assign(refresher, { complete: () => Promise.resolve() });
    refresher.dispatchEvent(new CustomEvent('ionRefresh'));
    await settle(fixture);
  }

  const formationSelect = (fixture: ComponentFixture<unknown>) =>
    (fixture.nativeElement as HTMLElement).querySelector('ion-select')!;

  async function chooseFormation(fixture: ComponentFixture<unknown>, formation: string): Promise<void> {
    formationSelect(fixture).dispatchEvent(new CustomEvent('ionChange', { detail: { value: formation } }));
    await settle(fixture);
  }

  const budgetChips = (fixture: ComponentFixture<unknown>) => [
    ...(fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('button.chip'),
  ];

  function chooseBudget(fixture: ComponentFixture<unknown>, label: string): void {
    budgetChips(fixture)
      .find((chip) => chip.textContent?.trim() === label)!
      .click();
  }

  /** Plan verwerfen und die Nachfrage dazu bestätigen. */
  async function discard(fixture: ComponentFixture<unknown>): Promise<void> {
    const alert = { present: () => Promise.resolve(), onDidDismiss: () => Promise.resolve({ role: 'destructive' }) };
    vi.spyOn(TestBed.inject(AlertController), 'create').mockResolvedValue(alert as unknown as HTMLIonAlertElement);
    await clickButton(fixture, 'Plan verwerfen');
  }

  async function failOffline(fixture: ComponentFixture<unknown>, request: TestRequest): Promise<void> {
    request.error(new ProgressEvent('error'));
    await settle(fixture);
  }

  const methods = (requests: TestRequest[]) => requests.map((request) => request.request.method);

  it('lädt nach einer Benachrichtigung still neu', async () => {
    const { fixture, notify, requests } = await open(null);
    expect(textOf(fixture)).toContain('bei Tom');

    await notify(fixture);
    await answer(fixture, requests()[0], null, 204);
    expect(textOf(fixture)).toContain('bei Tom');
    expect(textOf(fixture)).not.toContain('Wird neu berechnet');
    await answer(fixture, requests()[0], suggestion('Anna'));
    expect(textOf(fixture)).toContain('bei Anna');
    expect(requests()).toHaveLength(0);
  });

  it('zeigt beim erneuten Öffnen den gemerkten Stand und lädt ihn still neu', async () => {
    const { fixture, open: openPage, requests } = await open(null);
    fixture.destroy();

    const again = await openPage(DreamTeamPage);
    expect(textOf(again)).toContain('bei Tom');
    await answer(again, requests()[0], null, 204);
    await answer(again, requests()[0], suggestion('Anna'));
    expect(textOf(again)).toContain('bei Anna');
    expect(requests()).toHaveLength(0);
  });

  it('behält die eigene Elf, wenn das stille Laden scheitert', async () => {
    const { fixture, notify, requests } = await open(plan('Eigener'));
    expect(textOf(fixture)).toContain('Eigener');

    await notify(fixture);
    await answer(fixture, requests()[0], {}, 500);
    expect(textOf(fixture)).toContain('Eigener');
    expect(textOf(fixture)).not.toContain('konnte nicht');
    expect(requests()).toHaveLength(0);
  });

  it.each([204, 500])('lädt nach einem Tausch noch einmal, wenn die Antwort (%i) ihn nicht kennt', async (status) => {
    const { fixture, notify, requests } = await open(null);
    await notify(fixture);
    const [late] = requests();

    await swapKeeper(fixture, 'Getauscht');
    await save(fixture);
    const sent = requests();
    expect(methods(sent)).toEqual(['PUT']);
    await answer(fixture, sent[0], null, 204);

    await answer(fixture, late, status === 204 ? null : {}, status);
    expect(textOf(fixture)).toContain('Getauscht');

    await answer(fixture, requests()[0], plan('Getauscht'));
    await answer(fixture, requests()[0], suggestion('Anna'));
    expect(textOf(fixture)).toContain('Getauscht');
    expect(requests()).toHaveLength(0);
  });

  it('wartet mit dem Neuladen, solange eine Änderung nicht gespeichert ist', async () => {
    const { fixture, notify, requests } = await open(null);
    await swapKeeper(fixture, 'Getauscht');
    await notify(fixture);
    const early = requests(); // ist die Wartezeit hier schon um, ist das Speichern bereits unterwegs
    await save(fixture);
    const sent = [...early, ...requests()];
    expect(methods(sent)).toEqual(['PUT']);

    await answer(fixture, sent[0], null, 204);
    expect(methods(requests())).toEqual(['GET']);
  });

  it('speichert ohne Netz nach einer Benachrichtigung noch einmal und lädt dann neu', async () => {
    const { fixture, notify, requests } = await open(null);
    await swapKeeper(fixture, 'Getauscht');
    await save(fixture);
    await failOffline(fixture, requests()[0]);
    expect(textOf(fixture)).toContain('nicht gespeichert – offline');

    await notify(fixture);
    const sent = requests();
    expect(methods(sent)).toEqual(['PUT']);
    await answer(fixture, sent[0], null, 204);
    expect(methods(requests())).toEqual(['GET']);
  });

  it('behält beim Herunterziehen einen Tausch, der sich nicht speichern lässt', async () => {
    const { fixture, requests } = await open(plan('Eigener'));
    await swapKeeper(fixture, 'Getauscht');
    await save(fixture);
    await failOffline(fixture, requests()[0]);

    await pull(fixture);
    await failOffline(fixture, requests()[0]);
    await answer(fixture, requests()[0], plan('Eigener'));
    await answer(fixture, requests()[0], suggestion('Tom'));
    expect(textOf(fixture)).toContain('Getauscht');
    expect(textOf(fixture)).toContain('nicht gespeichert – offline');
  });

  it('behält einen Tausch, der beim Herunterziehen schneller gespeichert als geladen ist', async () => {
    const { fixture, requests } = await open(plan('Eigener'));
    await pull(fixture);
    const [late] = requests();
    await swapKeeper(fixture, 'Getauscht');
    await save(fixture);
    await answer(fixture, requests()[0], null, 204);

    await answer(fixture, late, plan('Eigener'));
    await answer(fixture, requests()[0], suggestion('Tom'));
    expect(textOf(fixture)).toContain('Getauscht');
    expect(methods(requests())).toEqual(['GET']); // gleicht mit dem Server ab, was der alte Plan nicht enthielt
  });

  it('behält einen Tausch, der beim Herunterziehen noch auf das vorige Speichern wartet', async () => {
    const { fixture, requests } = await open(plan('Eigener'));
    await swapKeeper(fixture, 'Erster');
    await pull(fixture);
    const [first] = requests();
    await swapKeeper(fixture, 'Zweiter');
    await answer(fixture, first, null, 204);
    const sent = requests();
    const late = sent.find((request) => request.request.method === 'GET')!;
    await save(fixture);
    const second = [...sent, ...requests()].find((request) => request.request.method === 'PUT')!;
    await answer(fixture, second, null, 204);

    await answer(fixture, late, plan('Erster'));
    expect(textOf(fixture)).toContain('Zweiter');
  });

  it('behält einen Tausch, solange beim Herunterziehen nur noch der Vorschlag fehlt', async () => {
    const { fixture, requests } = await open(null);
    await pull(fixture);
    await answer(fixture, requests()[0], null, 204);
    const [late] = requests();
    await swapKeeper(fixture, 'Getauscht');

    await answer(fixture, late, suggestion('Anna'));
    expect(textOf(fixture)).toContain('Getauscht');

    const early = requests();
    await save(fixture);
    await answer(fixture, [...early, ...requests()][0], null, 204);
    expect(methods(requests())).toEqual(['GET']);
  });

  it('behält ein gerade gewähltes Budget, wenn man gleich danach herunterzieht', async () => {
    const { fixture, requests } = await open(plan('Eigener'));
    chooseBudget(fixture, '100.000.000');
    await pull(fixture);
    const sent = requests();
    expect(methods(sent)).toEqual(['GET']);
    await answer(fixture, sent[0], suggestion('Anna'));
    await save(fixture);
    expect(requests()[0].request.body).toMatchObject({ budget: 100_000_000 });
  });

  it('behält ein Budget, das man während des Herunterziehens wählt', async () => {
    const { fixture, requests } = await open(plan('Eigener'));
    await swapKeeper(fixture, 'Getauscht');
    await pull(fixture);
    const [saving] = requests();
    chooseBudget(fixture, '100.000.000');
    const [late] = requests();
    await answer(fixture, late, suggestion('Anna'));

    await answer(fixture, saving, null, 204);
    const sent = requests();
    await save(fixture);
    const all = [...sent, ...requests()];
    expect(methods(all)).toEqual(['PUT']);
    expect(all[0].request.body).toMatchObject({ budget: 100_000_000 });
  });

  it('lädt nach dem Herunterziehen nicht die alte Liga, wenn inzwischen eine andere gewählt ist', async () => {
    const { fixture, requests, selectLeague } = await open(plan('Eigener'));
    await swapKeeper(fixture, 'Getauscht');
    await pull(fixture);
    const [saving] = requests();
    selectLeague('t2');
    await settle(fixture);
    await answer(fixture, requests()[0], null, 204);
    await answer(fixture, requests()[0], suggestion('Anna'));

    await answer(fixture, saving, null, 204);
    expect(requests()).toHaveLength(0);
    expect(textOf(fixture)).toContain('bei Anna');
  });

  it('zeigt nach einem Ligawechsel mit "Mein Wert" schon beim ersten Vorschlag die Elf der neuen Liga', async () => {
    const { fixture, requests, selectLeague } = await open({
      ...plan('Eigener'),
      budget: 95_000_000,
      useOwnBudget: true,
    });
    selectLeague('t2');
    await settle(fixture);
    await answer(fixture, requests()[0], null, 204);
    await answer(fixture, requests()[0], { ...suggestion('Anna'), ownBudget: 70_000_000 });
    expect(textOf(fixture)).toContain('bei Anna');
    expect(textOf(fixture)).not.toContain('Eigener');
    expect(requests().map((request) => request.request.params.get('budget'))).toEqual(['70000000']);
  });

  it('stellt nach einem gescheiterten Formationswechsel den Vorschlag wieder her', async () => {
    const { fixture, requests } = await open(plan('Eigener'));
    await chooseFormation(fixture, '3-5-2');
    expect(formationSelect(fixture).value).toBe('3-5-2');
    await answer(fixture, requests()[0], {}, 500);
    expect(formationSelect(fixture).value).toBe('4-4-2');

    await clickButton(fixture, 'Vorschlag wiederherstellen');
    await save(fixture);
    expect(requests()[0].request.body).toMatchObject({
      formation: '4-4-2',
      slotPlayerIds: eleven('Tom').map((p) => p.playerId),
    });
  });

  it('speichert einen Tausch mit der gezeigten Formation, solange die neue noch lädt', async () => {
    const { fixture, requests } = await open(plan('Eigener'));
    await chooseFormation(fixture, '3-5-2');
    const [late] = requests();
    await swapKeeper(fixture, 'Getauscht');
    await save(fixture);
    const [first] = requests();
    expect(first.request.body).toMatchObject({ formation: '4-4-2' });
    expect(TestBed.inject(DreamTeamService).recall('t1')?.formation).toBe('4-4-2');
    await answer(fixture, first, null, 204);

    await answer(fixture, late, suggestion('Anna', '3-5-2'));
    await save(fixture);
    expect(requests()[0].request.body).toMatchObject({
      formation: '3-5-2',
      slotPlayerIds: eleven('Anna', '3-5-2').map((p) => p.playerId),
    });
  });

  it('gibt Formation und Budget wieder frei, wenn man den Plan während des Ladens verwirft', async () => {
    const { fixture, requests } = await open(plan('Eigener'));
    await pull(fixture);
    const [late] = requests();
    expect(budgetChips(fixture).some((chip) => chip.disabled)).toBe(true);

    await discard(fixture);
    for (const request of requests()) {
      const isDelete = request.request.method === 'DELETE';
      await answer(fixture, request, isDelete ? null : suggestion('Anna'), isDelete ? 204 : 200);
    }
    await answer(fixture, late, plan('Eigener'));
    expect(budgetChips(fixture).some((chip) => chip.disabled)).toBe(false);
    expect(textOf(fixture)).toContain('bei Anna');
    expect(textOf(fixture)).not.toContain('Eigener');
  });

  it('setzt die beste Elf aus dem Kader für die gewählte Formation ein und speichert sie', async () => {
    const { fixture, requests } = await open({
      ...plan('Eigener'),
      formation: '3-5-2',
      slots: eleven('Eigener', '3-5-2'),
    });
    await clickButton(fixture, 'Mein Kader');
    const [own] = requests();
    expect(own.request.url).toBe('https://server.test/api/leagues/t1/dreamteam/own-squad');
    expect(own.request.params.get('formation')).toBe('3-5-2');
    // Der Kader hat nur einen Stürmer: Ein Platz bleibt leer.
    const slots = [player('Kaderkeeper', 1), ...eleven('Tom', '3-5-2').slice(1, 10), null];
    await answer(fixture, own, { formation: '3-5-2', slots });
    expect(textOf(fixture)).toContain('Kaderkeeper');
    expect(textOf(fixture)).toContain('10/11');

    const [next] = requests();
    expect(next.request.params.get('formation')).toBe('3-5-2');
    await answer(fixture, next, suggestion('Anna', '3-5-2'));
    expect(textOf(fixture)).toContain('Kaderkeeper');
    expect(formationSelect(fixture).value).toBe('3-5-2');
    await save(fixture);
    expect(requests()[0].request.body).toMatchObject({
      formation: '3-5-2',
      slotPlayerIds: slots.map((p) => p?.playerId ?? null),
    });
  });

  it.each([
    [500, {}, 'konnte nicht geladen werden'],
    [200, { formation: '3-4-3', slots: Array(11).fill(null) }, 'noch kein Spieler'],
  ])('lässt die Elf stehen, wenn der Kader leer ist oder nicht lädt (%i)', async (status, body, text) => {
    const { fixture, requests } = await open(plan('Eigener'));
    await clickButton(fixture, 'Mein Kader');
    await answer(fixture, requests()[0], body, status);
    expect(textOf(fixture)).toContain(text);
    expect(textOf(fixture)).toContain('Eigener');
    await save(fixture);
    expect(requests()).toHaveLength(0);
  });

  it('leert alle Plätze, behält Formation und Budget und holt den Vorschlag zurück', async () => {
    const { fixture, requests } = await open({ ...plan('Eigener'), budget: 100_000_000 });
    await clickButton(fixture, 'Alle leeren');
    expect(textOf(fixture)).toContain('0/11');
    await save(fixture);
    const [saved] = requests();
    expect(saved.request.body).toMatchObject({
      formation: '4-4-2',
      budget: 100_000_000,
      slotPlayerIds: Array(11).fill(null),
    });
    await answer(fixture, saved, null, 204);

    await clickButton(fixture, 'Vorschlag wiederherstellen');
    expect(textOf(fixture)).toContain('11/11');
  });

  /** Anfrage beantworten, während die Seite verdeckt oder schon verlassen ist: gezeichnet wird nichts. */
  async function answerUnseen(request: TestRequest, body: object | null): Promise<void> {
    request.flush(body, { status: body ? 200 : 204, statusText: '' });
    await pause();
  }

  it('speichert eine Änderung in ihrer Liga, auch wenn beim Antworten schon eine andere gewählt ist', async () => {
    const { fixture, requests, selectLeague } = await open(null);
    chooseBudget(fixture, '100.000.000');
    const [late] = requests();
    fixture.destroy();
    selectLeague('t2');

    await answerUnseen(late, suggestion('Anna'));
    void TestBed.inject(DreamTeamService).flush();
    await pause();
    const sent = requests();
    expect(sent.map((request) => request.request.url)).toEqual(['https://server.test/api/leagues/t1/dreamteam/plan']);
    expect(sent[0].request.body).toMatchObject({ budget: 100_000_000 });
  });

  it('merkt sich eine Antwort auf der verdeckten Seite für ihre Liga, nicht für die inzwischen gewählte', async () => {
    const { open: openPage, notify, requests, selectLeague } = pageTest();
    const stack = await openPage(StackPage);
    const page = stack.componentInstance.pages.createComponent(DreamTeamPage);
    await settle(stack);
    await answer(stack, requests()[0], null, 204);
    await answer(stack, requests()[0], suggestion('Tom'));

    await notify(stack);
    const [late] = requests();
    page.changeDetectorRef.detach();
    selectLeague('t2');
    await answer(stack, late, null, 204);
    await answer(stack, requests()[0], suggestion('Anna'));
    const service = TestBed.inject(DreamTeamService);
    expect(service.recall('t1')?.team.players.at(-1)?.ownerName).toBe('Anna');
    expect(service.recall('t2')).toBeNull();

    // Wieder gezeigt, wechselt die Seite zur gewählten Liga.
    page.changeDetectorRef.reattach();
    await settle(stack);
    expect(requests().map((request) => request.request.url)).toEqual([
      'https://server.test/api/leagues/t2/dreamteam/plan',
    ]);
  });

  it('merkt sich nach "Plan verwerfen" den Vorschlag, auch wenn die Seite beim Antworten schon verlassen ist', async () => {
    const { fixture, open: openPage, requests } = await open(plan('Eigener'));
    await discard(fixture);
    const sent = requests();
    expect(methods(sent).sort()).toEqual(['DELETE', 'GET']);
    fixture.destroy();
    for (const request of sent) {
      await answerUnseen(request, request.request.method === 'DELETE' ? null : suggestion('Anna'));
    }

    const again = await openPage(DreamTeamPage);
    expect(textOf(again)).toContain('bei Anna');
    expect(textOf(again)).not.toContain('Eigener');
  });

  /** Seite verlassen, wieder öffnen, dort den Torwart tauschen und speichern. */
  async function swapOnNewPage(
    fixture: ComponentFixture<DreamTeamPage>,
    { open: openPage, requests }: Pick<PageTest, 'open' | 'requests'>,
  ): Promise<void> {
    fixture.destroy();
    const again = await openPage(DreamTeamPage);
    requests(); // das stille Laden der neuen Seite bleibt offen
    await swapKeeper(again, 'Getauscht');
    await save(again);
    await answer(again, requests()[0], null, 204);
  }

  it('ersetzt nach dem Verlassen nicht den neueren Stand der wieder geöffneten Seite', async () => {
    const { fixture, requests, ...test } = await open(null);
    await pull(fixture);
    const [late] = requests();
    await swapOnNewPage(fixture, { ...test, requests });

    await answerUnseen(late, null);
    for (const request of requests()) {
      await answerUnseen(request, suggestion('Anna'));
    }
    expect(TestBed.inject(DreamTeamService).recall('t1')?.slots[0]?.name).toBe('Getauscht');
  });

  it('speichert ein vor dem Verlassen gewähltes Budget nicht mehr über einen späteren Tausch', async () => {
    const { fixture, requests, ...test } = await open(null);
    chooseBudget(fixture, '100.000.000');
    const [late] = requests();
    await swapOnNewPage(fixture, { ...test, requests });

    await answerUnseen(late, suggestion('Anna'));
    const service = TestBed.inject(DreamTeamService);
    void service.flush();
    await pause();
    expect(requests()).toHaveLength(0);
    expect(service.recall('t1')?.slots[0]?.name).toBe('Getauscht');
  });
});
