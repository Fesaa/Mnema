import {computed, inject, Injectable, TemplateRef} from '@angular/core';
import {NavigationExtras, Router} from "@angular/router";
import {Role} from "../_models/user";
import {PageService} from "../_services/page.service";
import {translate, TranslocoService} from "@jsverse/transloco";
import {Breakpoint, UtilityService} from "../_services/utility.service";
import {ModalService} from "../_services/modal.service";
import {ListSelectModalComponent} from "../shared/_component/list-select-modal/list-select-modal.component";
import {filter, tap} from "rxjs";
import {NotificationService} from "../_services/notification.service";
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

export interface Button {
  icon: string;
  title: string;
  navUrl?: string;
  navExtras?: NavigationExtras;
  onClick?: () => void;
  /**
   * Button will not be grouped on mobile
   */
  standAlone?: boolean;
  requiredRoles?: Role[];
  badge?: string;
  tags?: string[];
}

export enum ButtonGroupKey {
  Actions = 0,
  Pages = 1,
  Settings = 2,

  Any = 9999,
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
  private readonly utilityService = inject(UtilityService);
  private readonly modalService = inject(ModalService);
  private readonly pageService = inject(PageService);
  private readonly router = inject(Router);

  translationReloaded = toSignal(this.transloco.events$.pipe(
    filter(event => event.type === 'translationLoadSuccess')
  ))

  pageGroup = computed<ButtonGroup>(() => {
    this.translationReloaded();

    return {
      key: ButtonGroupKey.Pages,
      title: translate('button-groups.pages.title'),
      icon: 'fa fa-thumbtack',
      buttons: this.pageService.pages().map<Button>(page => ({
        title: page.title,
        icon: `fa ${page.icon}`,
        navUrl: '/page',
        navExtras: { queryParams: { id: page.id } }
      })),
    };
  });

  actionGroup = computed<ButtonGroup>(() => {
    this.translationReloaded();

    let buttons = [
      {
        title: translate('button-groups.actions.monitored-series'),
        icon: 'fa fa-television',
        requiredRoles: [Role.Subscriptions],
        navUrl: '/monitored-series',
        standAlone: true,
      },
      {
        title: translate('button-groups.actions.downloads'),
        icon: 'fa fa-download',
        requiredRoles: [Role.Subscriptions],
        navUrl: '/active-downloads',
        standAlone: true,
        badge: this.activeDownloadsService.items().length > 0
          ? `${this.activeDownloadsService.items().length}` : undefined,
      },
      {
        title: translate('button-groups.actions.search-series'),
        icon: 'fa fa-magnifying-glass',
        requiredRoles: [Role.Subscriptions],
        navUrl: '/series-search',
      },
      {
        title: translate('button-groups.actions.add-from-url'),
        icon: 'fa fa-link',
        onClick: () => {
          const [modal] = this.modalService.open(AddFromUrlModalComponent, DefaultModalOptions);
          this.modalService.onClose$<ParsedSeriesUrl>(modal).subscribe(parsed => {
            const [_, component] = this.modalService.open(AddFromUrlResultModalComponent, DefaultModalOptions);
            component.result.set(parsed);
          });
        },
      },
      {
        title: translate('button-groups.actions.missing-chapters'),
        icon: 'fa fa-puzzle-piece',
        requiredRoles: [Role.Subscriptions],
        navUrl: '/missing-chapters',
      },
      {
        title: translate('button-groups.actions.notifications'),
        icon: 'fa fa-inbox',
        navUrl: '/notifications',
        badge: this.notificationService.notificationsCount() > 0
          ? `${this.notificationService.notificationsCount()}` : undefined,
      },
      {
        title: translate('button-groups.actions.import-scans'),
        icon: 'fa fa-file-import',
        navUrl: '/import-scans',
      },
      {
        title: translate('button-groups.actions.dropped-content'),
        icon: 'fa fa-upload',
        navUrl: '/dropped-content',
      },
      {
        title: translate('button-groups.settings.logout'),
        icon: 'fa fa-user-minus',
        onClick: () => {
          window.location.href = '/api/Auth/logout';
        },
      },
    ];

    if (!this.notificationService.notificationsEnabled()) {
      buttons = buttons.filter(btn => btn.navUrl !== '/notifications');
    }

    return {
      key: ButtonGroupKey.Actions,
      title: translate('button-groups.actions.title'),
      icon: 'fa fa-bars',
      buttons: buttons,
    };
  });

  settingsGroup = computed<ButtonGroup>(() => {
    this.translationReloaded();

    return {
      key: ButtonGroupKey.Settings,
      title: translate('button-groups.settings.title'),
      icon: 'fa fa-cogs',
      buttons: [
        {
          title: translate('button-groups.settings.preferences'),
          icon: 'fa fa-heart',
          navUrl: '/settings/preferences',
          tags: ['metadata', 'format'],
        },
        {
          title: translate('button-groups.settings.pages'),
          icon: 'fa fa-thumbtack',
          navUrl: '/settings/pages',
        },
        {
          title: translate('button-groups.settings.providers'),
          icon: 'fa fa-database',
          navUrl: '/settings/providers',
          tags: ['metadata', 'upstream', 'mangabaka', 'hardcover'],
        },
        {
          title: translate('button-groups.settings.integrations'),
          icon: 'fa fa-plug',
          navUrl: '/settings/integrations',
          tags: ['discord', 'kavita', 'qbit', 'download clients']
        },
        {
          title: translate('button-groups.settings.server'),
          icon: 'fa fa-server',
          navUrl: '/settings/server',
          tags: ['auth', 'keys', 'auth keys']
        },
        {
          title: translate('button-groups.settings.releases'),
          icon: 'fa fa-box-open',
          navUrl: '/settings/releases',
        },
        {
          title: translate('button-groups.settings.release-filters'),
          icon: 'fa fa-filter',
          navUrl: '/settings/release-filters',
          tags: ['filter', 'rules', 'nyaa'],
        },
      ],
    };
  });

  dashboardGroups = computed<ButtonGroup[]>(() => [
    this.actionGroup(),
    this.pageGroup(),
    this.settingsGroup(),
  ]);

  mobileMode = computed(() => this.utilityService.breakPoint() < Breakpoint.Desktop );

  groupedButtons(group: ButtonGroup) {
    return (this.mobileMode() ? group.buttons.filter(btn => !btn.standAlone) : []);
  }

  standAloneButtons(group: ButtonGroup) {
    return (this.mobileMode()
      ? group.buttons.filter(btn => !!btn.standAlone)
      : group.buttons);
  }

  groupBadge(group: ButtonGroup): string | undefined {
    const counts = this.groupedButtons(group)
      .map(btn => btn.badge)
      .filter(badge => !!badge)
      .map(badge => parseInt(badge!))
      .filter(num => !isNaN(num));

    if (counts.length === 0) return undefined;

    const total = counts.reduce((acc, curr) => acc + curr, 0);
    return total > 0 ? `${total}` : undefined;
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

  handleGroupClick(group: ButtonGroup, templ?: TemplateRef<any>): void {
    const [modal, component] = this.modalService.open(ListSelectModalComponent, {
      size: 'lg', centered: true,
    });

    component.title.set(group.title);
    component.inputItems.set(this.groupedButtons(group).map(btn => ({label: btn.title, value: btn})));
    component.showFooter.set(false);
    component.requireConfirmation.set(false);

    if (templ) {
      component.itemTemplate.set(templ);
    }

    this.modalService.onClose$<Button>(modal).pipe(
      tap(btn => this.handleButtonClick(btn))
    ).subscribe();
  }

}
