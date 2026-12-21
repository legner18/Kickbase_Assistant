import { answer, pageTest, settle, textOf } from '../testing/page-test';
import { LiveTimelineComponent } from './live-timeline.component';

describe('LiveTimelineComponent', () => {
  afterEach(() => vi.unstubAllGlobals());

  const timeline = {
    matchId: 'm1',
    playerId: 'p1',
    playerName: 'Leo Mitte',
    points: 55,
    fetchedAt: '2026-12-12T15:00:00Z',
    events: [
      { eventId: 'c', minute: 34, title: 'Tor', points: 60 },
      { eventId: 'b', minute: 9, title: 'Fehlpass', points: -5 },
      { eventId: 'a', minute: 0, title: 'Anpfiff', points: 0 },
    ],
  };

  it('zeigt alle Ereignisse mit Summe und blendet kleine auf Wunsch aus', async () => {
    const page = pageTest();
    const fixture = await page.open(LiveTimelineComponent, { matchId: 'm1', playerId: 'p1' });
    const [request] = page.requests();
    expect(request.request.url).toBe('https://server.test/api/leagues/t1/live-matches/m1/players/p1/timeline');
    await answer(fixture, request, timeline);

    expect(textOf(fixture)).toContain('+55 aus 2 Ereignissen');
    expect(textOf(fixture)).toContain('34′Tor+60');
    expect(textOf(fixture)).toContain('9′Fehlpass−5');
    expect(textOf(fixture)).not.toContain('folgen gleich');

    (fixture.nativeElement as HTMLElement).querySelector('button')?.click();
    await settle(fixture);
    expect(textOf(fixture)).not.toContain('Fehlpass');
    expect(textOf(fixture)).toContain('1 kleinere ausgeblendet (zusammen −5)');
  });

  it('lädt mit der Liste neu und behält bei einem Fehler die alten Ereignisse', async () => {
    const page = pageTest();
    const fixture = await page.open(LiveTimelineComponent, { matchId: 'm1', playerId: 'p1', version: 1 });
    await answer(fixture, page.requests()[0], timeline);

    fixture.componentRef.setInput('version', 2);
    await settle(fixture);
    const [reload] = page.requests();
    await answer(fixture, reload, null, 500);

    expect(textOf(fixture)).toContain('34′Tor+60');
    expect(textOf(fixture)).not.toContain('nicht geladen');
  });
});
