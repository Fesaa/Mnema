import {computed, inject, Injectable, signal} from '@angular/core';
import {HttpClient} from "@angular/common/http";
import {environment} from "@env/environment";
import {Activity, ActivityStatus} from "@mnema/_models/common/activity";
import {EventType} from "@mnema/_models/common/signalr";
import {SignalRService} from "./signal-r.service";
import {tap} from "rxjs";

const SEEN_KEY = 'mnema-activities-seen';

@Injectable({
  providedIn: 'root'
})
export class ActivityService {

  private readonly baseUrl = environment.apiUrl;

  private readonly httpClient = inject(HttpClient);
  private readonly signalR = inject(SignalRService);

  private readonly activities = signal<ReadonlyMap<string, Activity>>(new Map());
  private readonly seenUntil = signal(localStorage.getItem(SEEN_KEY) ?? '');

  private updatedDuringReload = new Set<string>();

  readonly running = computed(() => [...this.activities().values()]
    .filter(a => a.status === ActivityStatus.Running)
    .sort((a, b) => a.startedUtc.localeCompare(b.startedUtc)));

  readonly finished = computed(() => [...this.activities().values()]
    .filter(a => a.status !== ActivityStatus.Running)
    .sort((a, b) => b.finishedUtc!.localeCompare(a.finishedUtc!)));

  readonly hasUnseenFailure = computed(() => this.finished()
    .some(a => a.status === ActivityStatus.Failed && a.finishedUtc! > this.seenUntil()));

  constructor() {
    this.signalR.events$.subscribe(event => {
      if (event.type === EventType.ActivityUpdated) this.update(event.data as Activity);
    });

    this.signalR.connected$.subscribe(() => this.reload());
  }

  reload() {
    this.updatedDuringReload = new Set();

    this.httpClient.get<Activity[]>( this.baseUrl + `activities`).subscribe(loaded => {
      this.activities.update(current => {
        const next = new Map(loaded.map(a => [a.id, a]));

        for (const [id, activity] of current) {
          const other = next.get(id);
          if (other ? activity.revision > other.revision : this.updatedDuringReload.has(id)) {
            next.set(id, activity);
          }
        }

        return next;
      });
    });
  }

  dismissActivity(id: string) {
    return this.httpClient.delete(this.baseUrl + `activities/${id}`).pipe(
      tap(() => {
        this.activities.update(x => {
          const m = new Map(x);
          m.delete(id);
          return m;
        });
      })
    );
  }

  markSeen() {
    const latest = this.finished()[0]?.finishedUtc;
    if (!latest || latest <= this.seenUntil()) return;

    this.seenUntil.set(latest);
    localStorage.setItem(SEEN_KEY, latest);
  }

  private update(activity: Activity) {
    this.updatedDuringReload.add(activity.id);

    this.activities.update(current => {
      const existing = current.get(activity.id);
      if (existing && existing.revision >= activity.revision) return current;

      return new Map(current).set(activity.id, activity);
    });
  }
}
