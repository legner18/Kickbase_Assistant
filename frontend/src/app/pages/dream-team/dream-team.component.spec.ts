import { registerLocaleData } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import localeDe from '@angular/common/locales/de';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { LeagueContextService } from '../../core/league-context.service';
import { DreamTeam, DreamTeamPlan, DreamTeamPlayer } from '../../core/models';
import { DreamTeamComponent } from './dream-team.component';
import { parseMoney, planSlots, slotPositions, suggestedSlots } from './dream-team-slots';

function player(playerId: string, position: number, marketValue = 10_000_000): DreamTeamPlayer {
  return {
    playerId,
    name: `Spieler ${playerId}`,
    position,
    teamName: 'Team',
    marketValue,
    expectedPoints: 100,
    formPoints: 100,
    startProbability: 1,
    averagePoints: 100,
    status: 0,
    ownedByMe: false,
    ownerName: null,
  };
}

const ELEVEN = slotPositions('4-4-2').map((position, index) => player(`s${index}`, position));

const SUGGESTION: DreamTeam = {
  formation: '4-4-2',
  formations: ['4-4-2', '3-5-2'],
  budget: null,
  includeInjured: false,
  players: ELEVEN,
  totalMarketValue: 110_000_000,
  totalExpectedPoints: 1100,
  ownBudget: 200_000_000,
  message: null,
};

describe('Dreamteam-Plätze', () => {
  it('kennt die Position jedes Platzes', () => {
    expect(slotPositions('3-5-2')).toEqual([1, 2, 2, 2, 3, 3, 3, 3, 3, 4, 4]);
    expect(slotPositions('Unsinn')).toEqual(slotPositions('4-4-2'));
  });

  it('verteilt Vorschlag und gespeicherte Elf', () => {
    const suggested = suggestedSlots('4-4-2', [player('st', 4), player('tw', 1)]);
    expect(suggested.map((slot) => slot.player?.playerId ?? '-').join()).toBe('tw,-,-,-,-,-,-,-,-,st,-');

    const plan = planSlots('4-4-2', [null, player('a', 2)]);
    expect(plan.length).toBe(11);
    expect(plan[1].player?.playerId).toBe('a');
  });

  it('liest getippte Beträge', () => {
    expect(parseMoney('120.000.000 €')).toBe(120_000_000);
    expect(parseMoney('viel')).toBeNull();
  });
});

describe('DreamTeamComponent', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<DreamTeamComponent>;

  beforeEach(() => {
    registerLocaleData(localeDe);
    TestBed.configureTestingModule({
      imports: [DreamTeamComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(DreamTeamComponent);
    TestBed.inject(LeagueContextService).selectedLeagueId.set('t1');
  });

  async function settle(): Promise<void> {
    for (let i = 0; i < 4; i++) {
      fixture.detectChanges();
      await new Promise((resolve) => setTimeout(resolve));
    }
    fixture.detectChanges();
  }

  async function request(method: string, path: string): Promise<TestRequest> {
    await settle();
    return http.expectOne((r) => r.method === method && r.url.endsWith(path));
  }

  async function open(plan: DreamTeamPlan | null): Promise<void> {
    (await request('GET', '/dreamteam/plan')).flush(plan);
    (await request('GET', '/dreamteam')).flush(SUGGESTION);
    await settle();
  }

  const root = () => fixture.nativeElement as HTMLElement;
  const text = () => (root().textContent ?? '').replace(/\s+/g, ' ');

  it('zeigt ohne gespeicherte Elf den Vorschlag und speichert nichts', async () => {
    await open(null);

    expect(text()).toContain('11 / 11');
    expect(text()).not.toContain('Elf verwerfen');
    fixture.destroy();
    http.expectNone((r) => r.method === 'PUT');
  });

  it('tauscht einen Spieler und speichert die Elf', async () => {
    await open(null);
    root().querySelector<HTMLElement>('.slot')!.click(); // erster Stürmer
    (await request('GET', '/dreamteam/candidates')).flush([ELEVEN[9], player('neu', 4, 30_000_000)]);
    await settle();

    const options = root().querySelectorAll<HTMLButtonElement>('.candidate');
    expect(options[0].disabled).withContext('schon in der Elf').toBeTrue();
    options[1].click();
    fixture.destroy(); // Seite gleich verlassen: gespeichert wird trotzdem
    const save = http.expectOne((r) => r.method === 'PUT');

    expect(save.request.body).toEqual({
      formation: '4-4-2',
      budget: null,
      useOwnBudget: false,
      includeInjured: false,
      slotPlayerIds: ['s0', 's1', 's2', 's3', 's4', 's5', 's6', 's7', 's8', 'neu', 's10'],
    });
  });

  it('zeigt die gespeicherte Elf und rechnet das eigene Budget mit dem aktuellen Kontostand', async () => {
    (await request('GET', '/dreamteam/plan')).flush({
      formation: '4-4-2',
      budget: 150_000_000,
      useOwnBudget: true,
      includeInjured: false,
      slots: ELEVEN.map((p, index) => (index === 3 ? null : p)),
      removedCount: 1,
    });
    const first = await request('GET', '/dreamteam');
    expect(first.request.params.get('budget')).toBe('150000000');
    first.flush(SUGGESTION);
    const second = await request('GET', '/dreamteam');
    expect(second.request.params.get('budget')).toBe('200000000');
    second.flush(SUGGESTION);
    await settle();

    expect(text()).toContain('10 / 11');
    expect(text()).toContain('Platz geleert');
    expect(text()).toContain('noch 100.000.000 € frei');
  });

  const button = (label: string) =>
    [...root().querySelectorAll('button')].find((b) => b.textContent?.trim() === label) as HTMLButtonElement;

  it('setzt die beste Elf aus dem Kader für die gewählte Formation ein und speichert sie', async () => {
    await open(null);
    const select = root().querySelector('select')!;
    select.value = '3-5-2';
    select.dispatchEvent(new Event('change'));
    (await request('GET', '/dreamteam')).flush({ ...SUGGESTION, formation: '3-5-2' });
    await settle();

    const slots = slotPositions('3-5-2').map((position, index) => (index === 10 ? null : player(`k${index}`, position)));
    button('Meinen Kader einsetzen').click();
    const own = await request('GET', '/dreamteam/own-squad');
    expect(own.request.params.get('formation')).toBe('3-5-2');
    own.flush({ formation: '3-5-2', slots });
    await settle();

    expect(text()).toContain('10 / 11');
    fixture.destroy();
    const save = http.expectOne((r) => r.method === 'PUT');
    expect(save.request.body.formation).toBe('3-5-2');
    expect(save.request.body.slotPlayerIds).toEqual(slots.map((p) => p?.playerId ?? null));
  });

  it('lässt die Elf stehen, wenn der Kader leer ist oder nicht lädt', async () => {
    await open(null);
    button('Meinen Kader einsetzen').click();
    (await request('GET', '/dreamteam/own-squad')).flush({ formation: '3-4-3', slots: Array(11).fill(null) });
    await settle();
    expect(text()).toContain('noch kein Spieler');

    button('Meinen Kader einsetzen').click();
    (await request('GET', '/dreamteam/own-squad')).flush(null, { status: 500, statusText: 'Fehler' });
    await settle();
    expect(text()).toContain('konnte nicht geladen werden');
    expect(text()).toContain('11 / 11');
    fixture.destroy();
    http.expectNone((r) => r.method === 'PUT');
  });

  it('leert alle Plätze und behält die Formation', async () => {
    await open(null);
    button('Alle leeren').click();
    await settle();

    expect(text()).toContain('0 / 11');
    expect(button('Alle leeren').disabled).toBeTrue();
    fixture.destroy();
    const save = http.expectOne((r) => r.method === 'PUT');
    expect(save.request.body.formation).toBe('4-4-2');
    expect(save.request.body.slotPlayerIds).toEqual(Array(11).fill(null));
  });

  it('versucht eine gescheiterte Speicherung auf Wunsch noch einmal', async () => {
    await open(null);
    fixture.componentInstance.restore();
    fixture.componentInstance.retrySave();
    (await request('PUT', '/dreamteam/plan')).flush(null, { status: 500, statusText: 'Fehler' });
    await settle();
    expect(text()).toContain('nicht gespeichert');

    fixture.componentInstance.retrySave();
    (await request('PUT', '/dreamteam/plan')).flush({});
    await settle();
    expect(text()).not.toContain('nicht gespeichert');
    expect(text()).toContain('gespeichert');
  });

  it('lässt nach einem Ladefehler nichts bearbeiten, sonst ginge die gespeicherte Elf verloren', async () => {
    (await request('GET', '/dreamteam/plan')).flush(null, { status: 500, statusText: 'Fehler' });
    await settle();

    expect(text()).toContain('konnte nicht geladen werden');
    expect(root().querySelector('.slot')).toBeNull();
  });
});
