import { DecimalPipe } from '@angular/common';
import { Component, input, ChangeDetectionStrategy } from '@angular/core';
import { WhenPipe } from '../admin-format';
import { DataItem } from '../admin-models';

export interface DataGroup {
  key: string;
  title: string | null;
  items: DataItem[];
}

/** Bezeichnung, Anzahl, letzter Stand und Zustand je Datenart, auf Wunsch in benannten Blöcken. */
@Component({
  selector: 'app-admin-data-table',
  imports: [DecimalPipe, WhenPipe],
  template: `
    <table>
      <thead>
        <tr>
          <th scope="col">Daten</th>
          <th scope="col" class="num">Anzahl</th>
          <th scope="col">Letzter Stand</th>
        </tr>
      </thead>
      @for (group of groups(); track group.key) {
        <tbody>
          @if (group.title) {
            <tr class="group-row">
              <th colspan="3" scope="colgroup">{{ group.title }}</th>
            </tr>
          }
          @for (item of group.items; track item.key) {
            <tr>
              <td class="label">
                {{ item.label }}
                @if (item.note) {
                  <div class="note">{{ item.note }}</div>
                }
              </td>
              <td class="num">{{ item.count | number: '1.0-0' : 'de' }}</td>
              <td>
                <div class="latest">
                  <span class="date">{{ item.latest | when: now() : item.latestIsDate }}</span>
                  @switch (item.state) {
                    @case ('Missing') {
                      <span class="badge badge-critical">fehlt</span>
                    }
                    @case ('Stale') {
                      <span class="badge badge-warning">veraltet</span>
                    }
                    @case ('Ok') {
                      <span class="ok">aktuell</span>
                    }
                  }
                </div>
              </td>
            </tr>
          }
        </tbody>
      }
    </table>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    th,
    td {
      padding: 0.6rem 0.9rem 0.6rem 0;
      vertical-align: top;
    }

    th:last-child,
    td:last-child {
      width: 15rem;
      padding-right: 0;
    }

    .num {
      text-align: right;
    }

    .label {
      white-space: normal;
      overflow-wrap: anywhere;
    }

    .note {
      font-size: 0.8125rem;
      color: var(--text-muted);
    }

    .group-row,
    .group-row:hover {
      background: none;
    }

    .group-row th {
      width: auto;
      padding-top: 1.1rem;
      white-space: normal;
      color: var(--text-primary);
    }

    .latest {
      display: flex;
      flex-wrap: wrap;
      gap: 0.2rem 0.75rem;
    }

    .date {
      min-width: 7rem;
    }

    .ok {
      color: var(--status-good-ink);
    }

    /* Am Handy rutscht der Zustand unter das Datum, sonst läge er rechts außerhalb des Bildes. */
    @media (max-width: 640px) {
      th:last-child,
      td:last-child {
        width: 7rem;
      }
    }
  `,
})
export class AdminDataTableComponent {
  readonly groups = input.required<DataGroup[]>();
  readonly now = input.required<number>();
}
