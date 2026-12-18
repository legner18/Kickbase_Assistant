import { provideHttpClient } from '@angular/common/http';
import type { TestRequest } from '@angular/common/http/testing';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import type { DreamTeamPlanSave } from './dreamteam';
import { DreamTeamService, budgetChoiceOf, flattenSlots, unflattenSlots } from './dreamteam';
import { parseFormation } from './lineup';
import { SettingsService } from './settings.service';

describe('dreamteam', () => {
  it('liest die Budget-Auswahl aus dem Plan', () => {
    expect(budgetChoiceOf({ budget: null, useOwnBudget: false })).toEqual({ kind: 'none' });
    expect(budgetChoiceOf({ budget: 100_000_000, useOwnBudget: false })).toEqual({
      kind: 'fixed',
      value: 100_000_000,
    });
    expect(budgetChoiceOf({ budget: 87_000_000, useOwnBudget: true })).toEqual({ kind: 'own' });
    expect(budgetChoiceOf({ budget: null, useOwnBudget: true })).toEqual({ kind: 'own' });
  });

  it('legt Plätze in Server-Reihenfolge ab: Torwart, Abwehr, Mittelfeld, Sturm', () => {
    const slots = { 1: ['tw'], 2: ['a1', null, 'a3'], 3: ['m1', 'm2', null, 'm4', 'm5'], 4: ['s1', null] };
    expect(flattenSlots(slots)).toEqual(['tw', 'a1', null, 'a3', 'm1', 'm2', null, 'm4', 'm5', 's1', null]);
  });

  it('verteilt Plätze wieder auf die Formation', () => {
    const flat = ['tw', 'a1', null, 'a3', 'a4', 'm1', 'm2', 'm3', 'm4', 's1', 's2'];
    const slots = unflattenSlots(parseFormation('4-4-2')!, flat);
    expect(slots).toEqual({ 1: ['tw'], 2: ['a1', null, 'a3', 'a4'], 3: ['m1', 'm2', 'm3', 'm4'], 4: ['s1', 's2'] });
    expect(flattenSlots(slots)).toEqual(flat);
  });

  it('füllt fehlende Plätze leer auf und lässt überzählige weg', () => {
    expect(unflattenSlots(parseFormation('3-4-3')!, ['tw', 'a1'])).toEqual({
      1: ['tw'],
      2: ['a1', null, null],
      3: [null, null, null, null],
      4: [null, null, null],
    });
    const long = unflattenSlots(parseFormation('4-4-2')!, [...Array<string>(11).fill('x'), 'zuviel']);
    expect(flattenSlots(long)).toHaveLength(11);
  });
});

describe('Dreamteam-Plan speichern', () => {
  const plan = (keeper: string): DreamTeamPlanSave => ({
    formation: '4-4-2',
    budget: null,
    useOwnBudget: false,
    includeInjured: false,
    slotPlayerIds: [keeper],
  });
  const done = () => new Promise((resolve) => setTimeout(resolve));

  function setup() {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    TestBed.inject(SettingsService).serverUrl.set('https://server.test');
    const service = TestBed.inject(DreamTeamService);
    const http = TestBed.inject(HttpTestingController);
    return {
      service,
      /** Alle neuen Anfragen als "PUT erster" oder "DELETE"; beantwortet wird mit `answer`. */
      requests: () => http.match(() => true),
      save: async (keeper: string) => {
        service.schedulePlanSave('t1', plan(keeper));
        void service.flush();
        await done();
      },
      answer: async (request: TestRequest, status = 204) => {
        if (status === 0) {
          request.error(new ProgressEvent('error'));
        } else {
          request.flush(status < 300 ? null : { error: 'Geht nicht.' }, { status, statusText: String(status) });
        }
        await done();
      },
    };
  }
  const text = (requests: TestRequest[]) =>
    requests.map(({ request }) => [request.method, ...(request.body?.slotPlayerIds ?? [])].join(' '));

  it('holt nach, was ohne Netz gescheitert ist', async () => {
    const { service, requests, save, answer } = setup();
    await save('erster');
    await answer(requests()[0], 0);
    expect(service.planState('t1')).toBe('offline');

    void service.retryFailed();
    await done();
    const [again] = requests();
    expect(text([again])).toEqual(['PUT erster']);
    await answer(again);
    expect(service.planState('t1')).toBe('saved');

    void service.discardPlan('t1');
    await done();
    await answer(requests()[0], 0);
    void service.retryFailed();
    await done();
    const [deletion] = requests();
    expect(text([deletion])).toEqual(['DELETE']);
    await answer(deletion);
    expect(service.planState('t1')).toBe('none');
  });

  it('meldet eine Ablehnung und wiederholt sie nicht', async () => {
    const { service, requests, save, answer } = setup();
    await save('erster');
    await answer(requests()[0], 400);
    expect(service.planState('t1')).toBe('error');
    expect(service.planError('t1')).toBe('Geht nicht.');

    void service.retryFailed();
    await done();
    expect(requests()).toHaveLength(0);
  });

  it('wiederholt keinen Stand, den ein neuerer schon ersetzt hat', async () => {
    const { service, requests, save, answer } = setup();
    await save('erster');
    const [first] = requests();
    await save('zweiter');
    await save('dritter');
    expect(requests()).toHaveLength(0); // wartet auf den ersten

    await answer(first, 0);
    const [newest] = requests();
    expect(text([newest])).toEqual(['PUT dritter']);
    await answer(newest);
    expect(service.planState('t1')).toBe('saved');

    void service.retryFailed();
    await done();
    expect(requests()).toHaveLength(0);
  });

  it.each([204, 0])(
    'löscht einen verworfenen Plan endgültig, wenn vorher noch ein Speichern läuft (Antwort %i)',
    async (status) => {
      const { service, requests, save, answer } = setup();
      await save('erster');
      const [put] = requests();
      void service.discardPlan('t1');
      await answer(put, status);
      expect(service.planState('t1')).toBe('saving');

      const [deletion] = requests();
      expect(text([deletion])).toEqual(['DELETE']);
      await answer(deletion);
      expect(service.planState('t1')).toBe('none');

      void service.retryFailed();
      await done();
      expect(requests()).toHaveLength(0);
    },
  );
});
