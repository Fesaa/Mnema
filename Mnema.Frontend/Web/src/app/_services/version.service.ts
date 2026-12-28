import {computed, effect, inject, Service, signal} from '@angular/core';
import {environment} from "@env/environment";
import {HttpClient} from "@angular/common/http";
import {SettingsService} from "@mnema/_services/settings.service";
import {ReleaseInfo} from "@mnema/_models/settings/release-info";
import {tap} from "rxjs";
import {ModalService} from "@mnema/_services/modal.service";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {ReleasesModalComponent} from "@mnema/nav-header/releases-modal/releases-modal.component";

@Service()
export class VersionService {

  private readonly baseUrl = environment.apiUrl;
  private readonly httpClient = inject(HttpClient);

  private readonly settingsService = inject(SettingsService);
  private readonly modalService = inject(ModalService);

  private readonly _releases = signal<ReleaseInfo[]>([]);
  public readonly releases = this._releases.asReadonly();
  private readonly _version = signal<string>('');
  public readonly version = this._version.asReadonly();

  public readonly updateAvailable = computed(() => {
    const releases = this.releases();
    return releases.length > 0 && !releases[0].isInstalled;
  })

  constructor() {
    effect(() => {
      if (!this.settingsService.isAuthenticated()) return;

      this.getReleases().pipe(
        tap(r => this._releases.set(r)),
      ).subscribe();
      this.getCurrentVersion().pipe(
        tap(v => this._version.set(v)),
      ).subscribe();
    });
  }

  getReleases() {
    return this.httpClient.get<ReleaseInfo[]>(this.baseUrl + 'version/releases');
  }

  getCurrentVersion() {
    return this.httpClient.get<string>(this.baseUrl + 'version/');
  }

  openReleases() {
    this.modalService.open(ReleasesModalComponent, DefaultModalOptions);
  }

}
