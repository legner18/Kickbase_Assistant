import { LiveProjectionPlayer, playerStateLabel } from './live-projection';

function player(state: LiveProjectionPlayer['state'], match: Partial<LiveProjectionPlayer['match']> | null = {}): LiveProjectionPlayer {
  return {
    playerId: 'p1',
    playerName: 'Max Torwart',
    position: 1,
    teamName: 'Team Nord',
    hasDetail: true,
    state,
    points: 0,
    expectedRemaining: 0,
    projectedPoints: 0,
    averagePoints: 60,
    startProbability: null,
    eventKeys: [],
    sentOff: null,
    hasTimeline: false,
    match:
      match === null
        ? null
        : {
            matchId: 'm1',
            status: 'Live',
            minute: null,
            playedMinutes: null,
            kickoffAt: '2026-12-12T14:30:00Z',
            opponent: 'Team Süd',
            isHome: true,
            ...match,
          },
  };
}

describe('live-projection', () => {
  it('beschreibt den Stand eines Spielers', () => {
    expect(playerStateLabel(player('Running', { minute: '67' }))).toBe('läuft · 67′');
    expect(playerStateLabel(player('Running', { minute: null, playedMinutes: 30 }))).toBe('läuft · 30′');
    expect(playerStateLabel(player('Finished', { status: 'Finished' }))).toBe('beendet');
    expect(playerStateLabel(player('NotStarted', { status: 'NotStarted' }))).toBe('noch nicht gespielt');
    expect(playerStateLabel(player('NotPlaying'))).toBe('nicht in der Startelf');
    expect(playerStateLabel(player('NotPlaying', { status: 'Finished' }))).toBe('nicht eingesetzt');
    expect(playerStateLabel(player('NoMatch', null))).toBe('kein Spiel');
  });
});
