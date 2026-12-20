import {effect, inject, Injectable, signal} from '@angular/core';
import {HttpClient, HttpParams} from '@angular/common/http';
import {environment} from "../../environments/environment";
import {Notification} from "@mnema/_models/common/notifications";
import {PagedList} from "@mnema/_models/common/paged-list";
import {SignalRService} from "./signal-r.service";
import {map, tap} from "rxjs";
import {SettingsService} from "@mnema/_services/settings.service";
import {EventType} from "@mnema/_models/common/signalr";

@Injectable({
  providedIn: 'root'
})
export class NotificationService {
  private baseUrl = environment.apiUrl + "notifications";
  private readonly http = inject(HttpClient);
  private readonly signalR = inject(SignalRService);
  private readonly settingsService = inject(SettingsService);

  notificationsCount = signal(0);
  notificationsEnabled = signal(false);

  constructor() {
    effect(() => {
      if (this.settingsService.isAuthenticated()) {
        this.reload();
        this.enabled().subscribe();
      }
    });

    this.signalR.events$.subscribe(event => {
      if (event.type === EventType.NotificationAdd) {
        const amount: number = event.data.amount;
        this.notificationsCount.update(n => n + amount);
      }
      if (event.type === EventType.NotificationRead) {
        const amount: number = event.data.amount;
        this.notificationsCount.update(n => Math.max(0, n - amount));
      }
    });
  }

  enabled() {
    return this.http.get(this.baseUrl + '/enabled', {responseType: 'text'}).pipe(
      map(res => res.toLowerCase() === 'true'),
      tap(enabled => this.notificationsEnabled.set(enabled))
    );
  }

  reload() {
    this.amount().subscribe(amount => {
      this.notificationsCount.set(amount);
    });
  }

  all(pageNumber: number, pageSize: number) {
    const params = new HttpParams().set("pageNumber", pageNumber).set("pageSize", pageSize);

    return this.http.get<PagedList<Notification>>(`${this.baseUrl}/all`, { params });
  }

  recent(limit: number = 5) {
    return this.http.get<Notification[]>(`${this.baseUrl}/recent?limit=${limit}`)
  }

  amount() {
    return this.http.get<number>(`${this.baseUrl}/amount`);
  }

  markAsRead(id: number) {
    return this.http.post<any>(`${this.baseUrl}/${id}/read`, {});
  }

  markAsUnread(id: number) {
    return this.http.post<any>(`${this.baseUrl}/${id}/unread`, {});
  }

  deleteNotification(id: number) {
    return this.http.delete<any>(`${this.baseUrl}/${id}`);
  }

  readMany(ids: number[]) {
    return this.http.post(`${this.baseUrl}/many/read`, ids);
  }

  deleteMany(ids: number[]) {
    return this.http.post(`${this.baseUrl}/many/delete`, ids);
  }
}
