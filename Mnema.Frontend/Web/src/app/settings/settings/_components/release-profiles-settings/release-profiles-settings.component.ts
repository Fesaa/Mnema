import {ChangeDetectionStrategy, Component, inject, signal} from '@angular/core';
import {translate, TranslocoDirective} from "@jsverse/transloco";
import {switchMap, tap} from "rxjs";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {EmptyGuid, ReleaseProfile} from "@mnema/_models/settings/release-profile";
import {ModalService} from "@mnema/_services/modal.service";
import {ReleaseProfileService} from "@mnema/_services/release-profile.service";
import {ToastService} from "@mnema/_services/toast.service";
import {
  EditReleaseProfileModalComponent
} from "@mnema/settings/settings/_components/release-profiles-settings/_components/edit-release-profile-modal/edit-release-profile-modal.component";
import {ItemListComponent} from "@mnema/shared/_component/item-list/item-list.component";

@Component({
  selector: 'app-release-profiles-settings',
  imports: [
    TranslocoDirective,
    ItemListComponent,
  ],
  templateUrl: './release-profiles-settings.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReleaseProfilesSettingsComponent {

  private readonly modalService = inject(ModalService);
  private readonly toastService = inject(ToastService);
  private readonly profileService = inject(ReleaseProfileService);

  protected readonly profiles = signal<ReleaseProfile[] | null>(null);

  constructor() {
    this.refresh().subscribe();
  }

  protected add() {
    this.edit({
      id: EmptyGuid,
      name: '',
      isDefault: this.profiles()?.length === 0,
      minimumScore: 0,
      upgradesEnabled: false,
      upgradeUntilScore: 0,
      rules: [],
    });
  }

  protected duplicate(profile: ReleaseProfile) {
    this.edit({
      ...profile,
      id: EmptyGuid,
      name: translate('settings.release-profiles.copy-name', {name: profile.name}),
      isDefault: false,
    });
  }

  protected edit(profile: ReleaseProfile) {
    const [modal, component] = this.modalService.open(EditReleaseProfileModalComponent, {
      ...DefaultModalOptions,
      size: 'xl',
      fullscreen: 'md',
      backdrop: 'static',
      ariaLabelledBy: 'release-profile-title',
    });
    component.profile.set(profile);

    this.modalService.onClose$(modal).pipe(
      switchMap(() => this.refresh()),
    ).subscribe();
  }

  protected async remove(profile: ReleaseProfile) {
    if (!await this.modalService.confirm({
      question: translate('settings.release-profiles.confirm-delete', {name: profile.name})
    })) {
      return;
    }

    this.profileService.delete(profile.id).pipe(
      tap(() => this.toastService.successLoco('settings.release-profiles.toasts.delete', {}, {name: profile.name})),
      switchMap(() => this.refresh()),
    ).subscribe();
  }

  protected trackBy(_: number, profile: ReleaseProfile) {
    return profile.id;
  }

  private refresh() {
    return this.profileService.getProfiles().pipe(
      tap(profiles => this.profiles.set(
        profiles.sort((a, b) => Number(b.isDefault) - Number(a.isDefault) || a.name.localeCompare(b.name))
      )),
    );
  }
}
