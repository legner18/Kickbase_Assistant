import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { ApiService } from '../../core/api.service';
import { NewsItem } from '../../core/models';
import { PushNotificationService } from '../../core/push-notification.service';

const CATEGORY_BADGES: Record<string, string> = {
  fit: 'badge-good',
  angeschlagen: 'badge-warning',
  fraglich: 'badge-warning',
  aufbautraining: 'badge-warning',
  verletzt: 'badge-critical',
  verletzung: 'badge-critical',
  gesperrt: 'badge-critical',
};

@Component({
  selector: 'app-news',
  imports: [DatePipe, RouterLink],
  templateUrl: './news.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './news.component.css',
})
export class NewsComponent implements OnInit {
  private readonly api = inject(ApiService);
  readonly push = inject(PushNotificationService);

  readonly news = signal<NewsItem[]>([]);
  readonly onlySquad = signal(false);
  readonly loading = signal(true);
  readonly failed = signal(false);

  constructor() {
    this.push.messages$.pipe(takeUntilDestroyed()).subscribe(() => this.load());
  }

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    const onlySquad = this.onlySquad();
    this.failed.set(false);
    this.api.getNews(onlySquad).subscribe({
      next: (news) => {
        // Eine langsame Antwort zum vorherigen Filter darf die aktuelle Liste nicht überschreiben.
        if (onlySquad === this.onlySquad()) {
          this.news.set(news);
          this.loading.set(false);
        }
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }

  onFilterClick(onlySquad: boolean): void {
    this.onlySquad.set(onlySquad);
    this.loading.set(true);
    this.load();
  }

  categoryBadge(category: string): string | null {
    return CATEGORY_BADGES[category.toLowerCase()] ?? null;
  }
}
