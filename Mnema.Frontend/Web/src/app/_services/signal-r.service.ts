import {effect, inject, Injectable, signal} from '@angular/core';
import {HubConnection, HubConnectionBuilder} from "@microsoft/signalr";
import {environment} from "../../environments/environment";
import {ReplaySubject, Subject} from "rxjs";
import {SettingsService} from "@mnema/_services/settings.service";
import {EventType, Event} from "@mnema/_models/common/signalr";

@Injectable({
  providedIn: 'root'
})
export class SignalRService {

  private readonly settingsService = inject(SettingsService);

  baseUrl = environment.apiUrl;
  private hubConnection!: HubConnection;

  private eventsSource = new ReplaySubject<Event<any>>(1);

  public events$ = this.eventsSource.asObservable();

  private connectedSource = new Subject<void>();
  public connected$ = this.connectedSource.asObservable();

  private readonly _disconnected = signal(false);
  /** The connection was lost or could not be made. False while connecting for the first time */
  readonly disconnected = this._disconnected.asReadonly();

  private readonly _reconnecting = signal(false);
  /** True while a {@link reconnect} is in progress */
  readonly reconnecting = this._reconnecting.asReadonly();

  constructor() {
    effect(() => {
      if (this.settingsService.isAuthenticated()) {
        this.startConnection()
      } else {
        this.stopConnection().catch(console.error).then(() => void 0);
      }
    });
  }

  stopConnection() {
    if (!this.hubConnection) return Promise.resolve();
    return this.hubConnection.stop();
  }

  /** Tries to connect again right away, also when automatic reconnecting has given up */
  async reconnect() {
    if (this._reconnecting()) return;

    this._reconnecting.set(true);
    try {
      // Can't be started while it is still waiting for its next automatic attempt
      await this.hubConnection.stop();
      await this.hubConnection.start();
      this.onConnected();
    } catch (error) {
      console.error('Error reconnecting to SignalR hub:', error);
    } finally {
      this._reconnecting.set(false);
    }
  }

  private onConnected() {
    this._disconnected.set(false);
    this.connectedSource.next();
  }

  startConnection() {
    this.hubConnection = new HubConnectionBuilder()
      .withUrl(this.baseUrl.substring(0, this.baseUrl.length - "api/".length) + "ws")
      .withAutomaticReconnect()
      .build();

    this.hubConnection
      .start()
      .then(() => this.onConnected())
      .catch((error) => {
        this._disconnected.set(true);
        console.error('Error connecting to SignalR hub:', error);
      });

    this.hubConnection.onreconnected(() => this.onConnected());
    this.hubConnection.onreconnecting(() => this._disconnected.set(true));
    this.hubConnection.onclose(() => this._disconnected.set(true));

    this.hubConnection.on(EventType.ContentSizeUpdate, (message) => {
      this.eventsSource.next({
        type: EventType.ContentSizeUpdate,
        data: message
      });
    });

    this.hubConnection.on(EventType.ContentProgressUpdate, (message) => {
      this.eventsSource.next({
        type: EventType.ContentProgressUpdate,
        data: message,
      });
    });

    this.hubConnection.on(EventType.AddContent, (message) => {
      this.eventsSource.next({
        type: EventType.AddContent,
        data: message
      });
    });

    this.hubConnection.on(EventType.DeleteContent, (message) => {
      this.eventsSource.next({
        type: EventType.DeleteContent,
        data: message
      });
    });

    this.hubConnection.on(EventType.ContentStateUpdate, (message) => {
      this.eventsSource.next({
        type: EventType.ContentStateUpdate,
        data: message
      });
    });

    this.hubConnection.on(EventType.Notification, (message) => {
      this.eventsSource.next({
        type: EventType.Notification,
        data: message
      });
    });

    this.hubConnection.on(EventType.NotificationAdd, (message) => {
      this.eventsSource.next({
        type: EventType.NotificationAdd,
        data: message
      });
    });

    this.hubConnection.on(EventType.NotificationRead, (message) => {
      this.eventsSource.next({
        type: EventType.NotificationRead,
        data: message
      });
    });

    this.hubConnection.on(EventType.ContentInfoUpdate, (message) => {
      this.eventsSource.next({
        type: EventType.ContentInfoUpdate,
        data: message
      });
    });

    this.hubConnection.on(EventType.BulkContentInfoUpdate, (message) => {
      this.eventsSource.next({
        type: EventType.BulkContentInfoUpdate,
        data: message
      });
    });

    this.hubConnection.on(EventType.MetadataRefreshed, (message) => {
      this.eventsSource.next({
        type: EventType.MetadataRefreshed,
        data: message
      });
    });

    this.hubConnection.on(EventType.ScanUpdated, (message) => {
      this.eventsSource.next({
        type: EventType.ScanUpdated,
        data: message
      });
    });

    this.hubConnection.on(EventType.ActivityUpdated, (message) => {
      this.eventsSource.next({
        type: EventType.ActivityUpdated,
        data: message
      });
    });
  }
}
