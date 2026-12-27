import {computed, inject, Injectable} from '@angular/core';
import {Router} from "@angular/router";
import {Role} from "@mnema/_models/user/user";
import {PageService} from "./page.service";
import {translate, TranslocoService} from "@jsverse/transloco";
import {ModalService} from "./modal.service";
import {VersionService} from "./version.service";
import {filter} from "rxjs";
import {NotificationService} from "./notification.service";
import {toSignal} from "@angular/core/rxjs-interop";
import {ActiveDownloadsService} from "../dashboard/active-downloads/active-downloads.service";
import {DefaultModalOptions} from "@mnema/_models/common/default-modal-options";
import {ParsedSeriesUrl} from "@mnema/_models/downloads/parsed-series-url";
import {
  AddFromUrlModalComponent
} from "@mnema/features/add-from-url/add-from-url-modal/add-from-url-modal.component";
import {
  AddFromUrlResultModalComponent
} from "@mnema/features/add-from-url/add-from-url-result-modal/add-from-url-result-modal.component";
import {
  ManualContentAddModalComponent
} from "@mnema/dashboard/_components/manual-content-add-modal/manual-content-add-modal.component";
import {Button, ButtonGroupKey, ButtonGroup} from "@mnema/_models/common/button-group";

@Injectable({
  providedIn: 'root',
})
export class ButtonGroupService {

  private readonly notificationService = inject(NotificationService);
  private readonly activeDownloadsService = inject(ActiveDownloadsService);
  private readonly transloco = inject(TranslocoService);
  private readonly modalService = inject(ModalService);
  private readonly pageService = inject(PageService);
  private readonly versionService = inject(VersionService);
  private readonly router = inject(Router);

  translationReloaded = toSignal(this.transloco.events$.pipe(
    filter(event => event.type === 'translationLoadSuccess')
  ))

  downloadsLink = computed<Button>(() => {
    this.translationReloaded();
    const count = this.activeDownloadsService.items().length;

    return {
      title: translate('app.button-groups.navigation.downloads'),
      icon: 'fa fa-download',
      requiredRoles: [Role.Subscriptions],
      navUrl: '/active-downloads',
      placement: {desktop: 'bar', mobile: 'bar'},
      badge: count > 0 ? `${count}` : undefined,
    };
  });

  seriesLink = computed<Button>(() => {
    this.translationReloaded();

    return {
      title: translate('app.button-groups.navigation.series'),
      icon: 'fa fa-television',
      requiredRoles: [Role.Subscriptions],
      navUrl: '/monitored-series',
      placement: {desktop: 'bar', mobile: 'bar'},
    };
  });

  searchSeriesLink = computed<Button>(() => {
    this.translationReloaded();

    return {
      title: translate('app.button-groups.search.search-series'),
      icon: 'fa fa-magnifying-glass',
      requiredRoles: [Role.Subscriptions],
      navUrl: '/series-search',
      placement: {desktop: 'bar'},
    };
  });

  notificationsLink = computed<Button | undefined>(() => {
    this.translationReloaded();
    if (!this.notificationService.notificationsEnabled()) return undefined;

    const count = this.notificationService.notificationsCount();

    return {
      title: translate('app.button-groups.navigation.notifications'),
      icon: 'fa fa-inbox',
      navUrl: '/notifications',
      badge: count > 0 ? `${count}` : undefined,
    };
  });

  logoutButton = computed<Button>(() => {
    this.translationReloaded();

    return {
      title: translate('app.button-groups.navigation.logout'),
      icon: 'fa fa-right-from-bracket',
      onClick: () => this.logout(),
    };
  });

  navigationGroup = computed<ButtonGroup>(() => {
    this.translationReloaded();

    const notifications = this.notificationsLink();

    return {
      key: ButtonGroupKey.Navigation,
      title: translate('app.button-groups.navigation.title'),
      icon: 'fa fa-compass',
      buttons: [
        this.downloadsLink(),
        this.seriesLink(),
        ...(notifications ? [notifications] : []),
        {
          title: translate('app.button-groups.navigation.releases'),
          icon: 'fa fa-info-circle',
          onClick: () => this.versionService.openReleases(),
          tags: ['version', 'changelog', 'update', 'nightly'],
        },
        this.logoutButton(),
      ],
    };
  });

  searchGroup = computed<ButtonGroup>(() => {
    this.translationReloaded();

    const pages = this.pageService.pages().map<Button>(page => ({
      title: page.title,
      icon: `fa ${page.icon}`,
      navUrl: '/page',
      navExtras: { queryParams: { id: page.id } }
    }));

    return {
      key: ButtonGroupKey.Search,
      title: translate('app.button-groups.search.title'),
      icon: 'fa fa-magnifying-glass',
      buttons: [
        ...pages,
        this.searchSeriesLink(),
        {
          title: translate('app.button-groups.search.missing-chapters'),
          icon: 'fa fa-puzzle-piece',
          requiredRoles: [Role.Subscriptions],
          navUrl: '/missing-chapters',
        },
      ],
    };
  });

  addGroup = computed<ButtonGroup>(() => {
    this.translationReloaded();

    return {
      key: ButtonGroupKey.Add,
      title: translate('app.button-groups.add.title'),
      icon: 'fa fa-plus',
      buttons: [
        {
          title: translate('app.button-groups.add.add-from-url'),
          icon: 'fa fa-link',
          onClick: () => this.openAddFromUrl(),
        },
        {
          title: translate('app.button-groups.add.upload-files'),
          icon: 'fa fa-upload',
          navUrl: '/series-search',
          navExtras: { queryParams: { hint: 'upload' } },
        },
        {
          title: translate('app.button-groups.add.manual-add'),
          icon: 'fa fa-pen-to-square',
          onClick: () => this.modalService.open(ManualContentAddModalComponent, DefaultModalOptions),
        },
        {
          title: translate('app.button-groups.add.import-run'),
          icon: 'fa fa-file-import',
          navUrl: '/import-runs',
        },
      ],
    };
  });

  settingsGroup = computed<ButtonGroup>(() => {
    this.translationReloaded();

    return {
      key: ButtonGroupKey.Settings,
      title: translate('app.button-groups.settings.title'),
      icon: 'fa fa-cogs',
      buttons: [
        {
          title: translate('app.button-groups.settings.server'),
          icon: 'fa fa-server',
          navUrl: '/settings/server',
          tags: ['auth', 'keys', 'auth keys']
        },
        {
          title: translate('app.button-groups.settings.preferences'),
          icon: 'fa fa-heart',
          navUrl: '/settings/preferences',
          tags: ['metadata', 'format'],
        },
        {
          title: translate('app.button-groups.settings.pages'),
          icon: 'fa fa-thumbtack',
          navUrl: '/settings/pages',
        },
        {
          title: translate('app.button-groups.settings.providers'),
          icon: 'fa fa-database',
          navUrl: '/settings/providers',
          tags: ['metadata', 'upstream', 'mangabaka', 'hardcover'],
        },
        {
          title: translate('app.button-groups.settings.release-profiles'),
          icon: 'fa fa-ranking-star',
          navUrl: '/settings/release-profiles',
          tags: ['torrent', 'score', 'rules', 'upgrades'],
        },
        {
          title: translate('app.button-groups.settings.integrations'),
          icon: 'fa fa-plug',
          navUrl: '/settings/integrations',
          tags: ['discord', 'kavita', 'qbit', 'download clients']
        },
      ],
    };
  });

  allGroups = computed<ButtonGroup[]>(() => [
    this.navigationGroup(),
    this.searchGroup(),
    this.addGroup(),
    this.settingsGroup(),
  ]);

  logout() {
    window.location.href = '/api/Auth/logout';
  }

  private openAddFromUrl() {
    const [modal] = this.modalService.open(AddFromUrlModalComponent, DefaultModalOptions);
    this.modalService.onClose$<ParsedSeriesUrl>(modal).subscribe(parsed => {
      const [_, component] = this.modalService.open(AddFromUrlResultModalComponent, DefaultModalOptions);
      component.result.set(parsed);
    });
  }

  handleButtonClick(button: Button, event?: Event): void {
    if (button.onClick) {
      event?.preventDefault();
      button.onClick();
    }

    if (button.navUrl) {
      event?.preventDefault();
      this.router.navigate([button.navUrl], button.navExtras)
        .catch(err => console.error(err));
    }
  }

}
