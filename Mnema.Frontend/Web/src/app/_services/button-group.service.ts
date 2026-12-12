import {computed, inject, Injectable} from '@angular/core';
import {NavigationExtras, Router} from "@angular/router";
import {Role} from "../_models/user";
import {PageService} from "./page.service";
import {translate, TranslocoService} from "@jsverse/transloco";
import {ModalService} from "./modal.service";
import {filter} from "rxjs";
import {NotificationService} from "./notification.service";
import {toSignal} from "@angular/core/rxjs-interop";
import {ActiveDownloadsService} from "../dashboard/active-downloads/active-downloads.service";
import {DefaultModalOptions} from "@mnema/_models/default-modal-options";
import {ParsedSeriesUrl} from "@mnema/_models/parsed-series-url";
import {
  AddFromUrlModalComponent
} from "@mnema/features/add-from-url/add-from-url-modal/add-from-url-modal.component";
import {
  AddFromUrlResultModalComponent
} from "@mnema/features/add-from-url/add-from-url-result-modal/add-from-url-result-modal.component";
import {
  ManualContentAddModalComponent
} from "@mnema/dashboard/_components/manual-content-add-modal/manual-content-add-modal.component";

export type ButtonPlacement = 'bar' | 'menu';

export interface Button {
  icon: string;
  title: string;
  navUrl?: string;
  navExtras?: NavigationExtras;
  onClick?: () => void;
  requiredRoles?: Role[];
  badge?: string;
  tags?: string[];
  placement?: Partial<Record<'desktop' | 'mobile', ButtonPlacement>>;
}

export enum ButtonGroupKey {
  Navigation = 0,
  Search = 1,
  Add = 2,
  Settings = 3,
}

export interface ButtonGroup {
  icon: string;
  title: string;
  key: ButtonGroupKey;
  buttons: Button[];
}

@Injectable({
  providedIn: 'root',
})
export class ButtonGroupService {

  private readonly notificationService = inject(NotificationService);
  private readonly activeDownloadsService = inject(ActiveDownloadsService);
  private readonly transloco = inject(TranslocoService);
  private readonly modalService = inject(ModalService);
  private readonly pageService = inject(PageService);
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
          title: translate('app.button-groups.add.import-scan'),
          icon: 'fa fa-file-import',
          navUrl: '/import-scans',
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
