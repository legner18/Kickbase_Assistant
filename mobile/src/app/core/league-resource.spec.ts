import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';

import { leagueResource } from './league-resource';
import { LeagueService } from './league.service';
import { RefreshService } from './refresh.service';

describe('leagueResource', () => {
  const selectedId = signal<string | null>('t1');
  /** Je Aufruf des Servers eine offene Antwort. */
  let calls: Subject<string>[] = [];

  @Component({ selector: 'app-resource-test', template: '' })
  class ResourceTestComponent {
    readonly data = leagueResource(() => {
      const answer = new Subject<string>();
      calls.push(answer);
      return answer;
    }, 'Fehler');
  }

  const answer = (index: number, text: string) => {
    calls[index].next(text);
    calls[index].complete();
  };
  const settle = () => new Promise((resolve) => setTimeout(resolve));

  function create() {
    calls = [];
    selectedId.set('t1');
    TestBed.configureTestingModule({ providers: [{ provide: LeagueService, useValue: { selectedId } }] });
    const fixture = TestBed.createComponent(ResourceTestComponent);
    fixture.detectChanges();
    const refresh = TestBed.inject(RefreshService);
    const tick = () => {
      refresh.tick.update((value) => value + 1);
      fixture.detectChanges();
    };
    return { data: fixture.componentInstance.data, tick };
  }

  it('behält beim stillen Neuladen die alten Daten, auch wenn es schiefgeht', async () => {
    const { data, tick } = create();
    answer(0, 'alt');
    await settle();
    expect(data.value()).toBe('alt');

    tick();
    expect(data.loading()).toBe(false);
    expect(data.value()).toBe('alt');
    calls[1].error(new Error('offline'));
    await settle();
    expect(data.value()).toBe('alt');
    expect(data.error()).toBeNull();

    tick();
    answer(2, 'neu');
    await settle();
    expect(data.value()).toBe('neu');
  });

  it('meldet den Fehler, wenn noch nichts da ist oder man selbst neu lädt', async () => {
    const { data, tick } = create();
    tick();
    calls[1].error(new Error('offline'));
    await settle();
    expect(data.error()).toBe('Fehler');
    expect(data.loading()).toBe(false);

    void data.reload();
    answer(2, 'da');
    await settle();
    expect(data.error()).toBeNull();
    void data.reload();
    calls[3].error(new Error('offline'));
    await settle();
    expect(data.error()).toBe('Fehler');
    expect(data.value()).toBe('da');
  });

  it('verwirft eine ältere Antwort, die nach der neueren kommt', async () => {
    const { data, tick } = create();
    tick();
    answer(1, 'neu');
    answer(0, 'alt');
    await settle();
    expect(data.value()).toBe('neu');
  });
});
